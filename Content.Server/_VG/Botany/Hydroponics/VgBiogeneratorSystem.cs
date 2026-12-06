using System.Linq;
using Content.Server._VG.NanoUI;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>
///     vg13 biogenerator.dm: produce in, activate for biomass (nutriment × biomass coefficient each, or 1 for produce
///     without any), spend it on products dropped by the machine or reagents poured into its beaker.
/// </summary>
public sealed class VgBiogeneratorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string Nutriment = "Nutriment";
    private static readonly SoundSpecifier Blender = new SoundPathSpecifier("/Audio/Machines/blender.ogg", AudioParams.Default.WithVariation(0.05f));

    /// <summary>vg13 check_cost(): sleep(30) before the product comes out.</summary>
    private static readonly TimeSpan ProductDelay = TimeSpan.FromSeconds(3);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBiogeneratorComponent, ComponentInit>((uid, comp, _) => _container.EnsureContainer<Container>(uid, comp.Container));
        SubscribeLocalEvent<VgBiogeneratorComponent, MapInitEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgBiogeneratorComponent, PowerChangedEvent>((uid, comp, _) => Changed((uid, comp)));
        SubscribeLocalEvent<VgBiogeneratorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgBiogeneratorComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnConveyorAct);
        SubscribeLocalEvent<VgBiogeneratorComponent, GetDumpableVerbEvent>((uid, _, args) => args.Verb = Loc.GetString("vg-biogenerator-dump-verb", ("machine", uid)));
        SubscribeLocalEvent<VgBiogeneratorComponent, DumpEvent>(OnDump);
        SubscribeLocalEvent<VgBiogeneratorComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgBiogeneratorComponent, EntInsertedIntoContainerMessage>((uid, comp, _) => Changed((uid, comp)));
        SubscribeLocalEvent<VgBiogeneratorComponent, EntRemovedFromContainerMessage>((uid, comp, _) => Changed((uid, comp)));

        SubscribeLocalEvent<VgBiogeneratorComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgBiogeneratorComponent, VgNanoActionEvent>(OnNanoAction);
    }

    private Container Contents(Entity<VgBiogeneratorComponent> ent) => _container.EnsureContainer<Container>(ent, ent.Comp.Container);

    public bool Processing(VgBiogeneratorComponent comp) => comp.ProcessingEnd != TimeSpan.Zero;

    private EntityUid? Beaker(Entity<VgBiogeneratorComponent> ent) => _itemSlots.GetItemOrNull(ent.Owner, ent.Comp.BeakerSlot);

    private void Changed(Entity<VgBiogeneratorComponent> ent)
    {
        UpdateIcon(ent);
        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 attackby(): produce goes in one at a time, up to 20, and a plant bag gives up its produce. Beakers go
    ///     in through the item slot.
    /// </summary>
    private void OnInteractUsing(Entity<VgBiogeneratorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        if (IsPlantBag(args.Used) && TryComp<Content.Shared.Storage.StorageComponent>(args.Used, out var bag))
        {
            args.Handled = true;
            if (FillFromBag(ent, args.User, System.Linq.Enumerable.ToList(bag.Container.ContainedEntities)))
                _audio.PlayPvs(bag.StorageInsertSound, ent);
            return;
        }

        if (!HasComp<VgGrownComponent>(args.Used))
            return;
        args.Handled = true;
        if (Processing(ent.Comp))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-biogenerator-processing"), null);
            return;
        }

        var contents = Contents(ent);
        if (contents.Count >= ent.Comp.Capacity)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-biogenerator-full-activate"), null);
            return;
        }

        if (_container.Insert(args.Used, contents))
            _vgPopup.Self(args.User, Loc.GetString("vg-biogenerator-put", ("item", args.Used), ("machine", ent.Owner)), null);
    }

    /// <summary>
    ///     vg13 conveyor_act(): a beaker on the belt goes in its slot if empty; otherwise, while it isn't processing, a
    ///     plant bag gives up its produce and produce goes in, up to 20.
    /// </summary>
    private void OnConveyorAct(Entity<VgBiogeneratorComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        if (!HasComp<VgGrownComponent>(args.Item) && !HasComp<Content.Shared.Storage.StorageComponent>(args.Item))
        {
            if (Beaker(ent) == null && _itemSlots.TryInsert(ent.Owner, ent.Comp.BeakerSlot, args.Item, null))
                args.Handled = true;
            return;
        }

        if (Processing(ent.Comp))
            return;
        var contents = Contents(ent);
        if (TryComp<Content.Shared.Storage.StorageComponent>(args.Item, out var bag))
        {
            foreach (var item in System.Linq.Enumerable.ToList(bag.Container.ContainedEntities))
            {
                if (contents.Count >= ent.Comp.Capacity)
                    break;
                if (HasComp<VgGrownComponent>(item))
                    _container.Insert(item, contents);
            }
            return;
        }

        if (contents.Count < ent.Comp.Capacity)
            args.Handled = _container.Insert(args.Item, contents);
    }

    /// <summary>SS14's dump verb does what clicking with the bag does.</summary>
    private void OnDump(Entity<VgBiogeneratorComponent> ent, ref DumpEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        args.PlaySound = FillFromBag(ent, args.User, args.DumpQueue);
    }

    private bool IsPlantBag(EntityUid uid)
    {
        if (Prototype(uid) is not { } proto)
            return false;
        return proto.ID == PlantBag || _proto.EnumerateAllParents<EntityPrototype>(proto.ID)
            .Any(p => p.id == PlantBag);
    }

    private const string PlantBag = "PlantBag";

    /// <summary>vg13 attackby() with a plant bag: its produce, until the machine holds 20. True if any went in.</summary>
    private bool FillFromBag(Entity<VgBiogeneratorComponent> ent, EntityUid user, IEnumerable<EntityUid> items)
    {
        if (Processing(ent.Comp))
        {
            _vgPopup.Self(user, Loc.GetString("vg-biogenerator-processing"), null);
            return false;
        }

        var contents = Contents(ent);
        if (contents.Count >= ent.Comp.Capacity)
        {
            _vgPopup.Self(user, Loc.GetString("vg-biogenerator-already-full"), null);
            return false;
        }

        var any = false;
        foreach (var item in items)
        {
            if (!HasComp<VgGrownComponent>(item))
                continue;
            any |= _container.Insert(item, contents);
            if (contents.Count >= ent.Comp.Capacity)
            {
                _vgPopup.Self(user, Loc.GetString("vg-biogenerator-filled"), null);
                return any;
            }
        }

        _vgPopup.Self(user, Loc.GetString("vg-biogenerator-emptied"), null);
        return any;
    }

    private void OnAltVerbs(Entity<VgBiogeneratorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || Contents(ent).Count == 0)
            return;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-biogenerator-eject-verb"),
            Act = () => EjectProduce(ent),
        });
    }

    /// <summary>vg13 Topic() "action" and "create".</summary>
    private void OnNanoAction(Entity<VgBiogeneratorComponent> ent, ref VgNanoActionEvent args)
    {
        switch (args.Action)
        {
            case "activate":
                Activate(ent, args.Actor);
                break;
            case "detach":
                if (Beaker(ent) is { } beaker)
                    _container.TryRemoveFromContainer(beaker);
                break;
            case "eject":
                EjectProduce(ent);
                break;
            case "menu":
                ent.Comp.Menu = VgBiogeneratorMenu.Menu;
                break;
            case "create" when args.TryGetString("recipe", out var recipe) && args.TryGetInt("amount", out var amount):
                Create(ent, recipe, amount);
                break;
            default:
                return;
        }

        Changed(ent);
    }

    /// <summary>vg13 interact(): the status, biomass and recipe list by category (biogen_recipe Render()).</summary>
    private void OnNanoData(Entity<VgBiogeneratorComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        var categories = new List<object>();
        foreach (var group in _proto.EnumeratePrototypes<VgBiogenRecipePrototype>()
                     .OrderBy(r => r.Order).ThenBy(r => r.ID)
                     .GroupBy(r => r.Category.Id))
        {
            var recipes = new List<object>();
            foreach (var recipe in group)
            {
                var name = Loc.GetString(recipe.Name);
                if (recipe.AmountPerUnit > 1)
                    name = Loc.GetString("vg-biogenerator-ui-units", ("name", name), ("units", recipe.AmountPerUnit));
                string? color = null;
                if (recipe.Result == null && recipe.Reagent is { } reagent && _proto.TryIndex(reagent, out var reagentProto))
                    color = reagentProto.SubstanceColor.ToHex();
                recipes.Add(new
                {
                    Id = recipe.ID,
                    Name = name,
                    Cost = recipe.Cost,
                    Proto = recipe.Result?.Id,
                    Color = color,
                    Amounts = recipe.OtherAmounts.Select(n => new
                    {
                        N = n,
                        Label = recipe.AmountPerUnit > 1
                            ? Loc.GetString("vg-biogenerator-ui-amount-units", ("units", n * recipe.AmountPerUnit))
                            : $"x{n}",
                        Cost = recipe.Cost * n,
                    }).ToList(),
                });
            }
            categories.Add(new { Name = Loc.GetString(group.Key), Recipes = recipes });
        }

        args.Data = new
        {
            Processing = Processing(comp),
            Points = MathF.Round(comp.Points, 2),
            Menu = comp.Menu.ToString(),
            HasBeaker = Beaker(ent) != null,
            HasProduce = Contents(ent).Count > 0,
            Categories = categories,
        };
    }

    /// <summary>vg13 activate(): the produce becomes biomass, and the machine works for a while.</summary>
    public void Activate(Entity<VgBiogeneratorComponent> ent, EntityUid? user)
    {
        var comp = ent.Comp;
        if (!_power.IsPowered(ent.Owner))
            return;
        if (Processing(comp))
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-biogenerator-working"), null);
            return;
        }

        var s = 0;
        foreach (var item in Contents(ent).ContainedEntities.ToList())
        {
            if (!HasComp<VgGrownComponent>(item))
                continue;
            s += 5;
            var nutriment = 0f;
            if (_solutions.TryGetSolution(item, VgGrownSystem.Solution, out _, out var solution))
                nutriment = solution.GetTotalPrototypeQuantity(Nutriment).Float();
            comp.Points += nutriment < 0.1f ? 1 : nutriment * comp.BiomassCoefficient;
            QueueDel(item);
        }

        if (s == 0)
        {
            comp.Menu = VgBiogeneratorMenu.Void;
            return;
        }

        // vg13 sleep(speed_coefficient * (S + 15)) in deciseconds.
        comp.ProcessingEnd = _timing.CurTime + TimeSpan.FromSeconds(comp.SpeedCoefficient * (s + 15) / 10f);
        comp.PendingRecipe = null;
        _audio.PlayPvs(Blender, ent);
        UpdateIcon(ent);
    }

    /// <summary>vg13 create_product(): pays for <paramref name="amount"/> of a recipe, which comes out shortly.</summary>
    public bool Create(Entity<VgBiogeneratorComponent> ent, string recipeId, int amount)
    {
        var comp = ent.Comp;
        if (Processing(comp) || Beaker(ent) == null || !_proto.TryIndex<VgBiogenRecipePrototype>(recipeId, out var recipe))
            return false;
        if (amount != 1 && !recipe.OtherAmounts.Contains(amount))
            return false;

        var cost = recipe.Cost * amount;
        if (cost > comp.Points)
        {
            comp.Menu = VgBiogeneratorMenu.NoPoints;
            return false;
        }

        comp.Points -= cost;
        comp.PendingRecipe = recipe.ID;
        comp.PendingAmount = amount;
        comp.ProcessingEnd = _timing.CurTime + ProductDelay;
        UpdateIcon(ent);
        return true;
    }

    private void Finish(Entity<VgBiogeneratorComponent> ent)
    {
        var comp = ent.Comp;
        comp.ProcessingEnd = TimeSpan.Zero;
        if (comp.PendingRecipe is { } id && _proto.TryIndex(id, out var recipe))
        {
            var units = recipe.AmountPerUnit * comp.PendingAmount;
            if (recipe.Reagent is { } reagent)
            {
                if (Beaker(ent) is { } beaker && _solutions.TryGetFitsInDispenser(beaker, out var soln, out _))
                    _solutions.TryAddReagent(soln.Value, reagent, units);
            }
            else if (recipe.Result is { } result)
            {
                var coords = _transform.GetMoverCoordinates(ent);
                if (_proto.Index(result).TryGetComponent<StackComponent>(out _, Factory))
                    _stack.SpawnMultipleAtPosition(result, units, coords);
                else
                {
                    for (var i = 0; i < units; i++)
                        Spawn(result, coords);
                }
            }

            comp.Menu = VgBiogeneratorMenu.Complete;
        }

        comp.PendingRecipe = null;
        comp.PendingAmount = 0;
        Changed(ent);
    }

    public void EjectProduce(Entity<VgBiogeneratorComponent> ent)
    {
        foreach (var item in Contents(ent).ContainedEntities.ToList())
            _container.TryRemoveFromContainer(item);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgBiogeneratorComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.ProcessingEnd != TimeSpan.Zero && now >= comp.ProcessingEnd)
                Finish((uid, comp));
        }
    }

    /// <summary>vg13 update_icon().</summary>
    private void UpdateIcon(Entity<VgBiogeneratorComponent> ent)
    {
        var beaker = Beaker(ent) != null;
        var state = !_power.IsPowered(ent.Owner) ? (beaker ? "biogen-off" : "biogen-offempty")
            : !beaker ? "biogen-empty"
            : Processing(ent.Comp) ? "biogen-work"
            : "biogen-stand";
        if (state == ent.Comp.IconState)
            return;
        ent.Comp.IconState = state;
        Dirty(ent);
    }

    private void UpdateUi(Entity<VgBiogeneratorComponent> ent) => _nano.Update(ent);
}
