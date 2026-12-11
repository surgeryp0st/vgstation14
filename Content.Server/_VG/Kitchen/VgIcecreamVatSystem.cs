using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.VGUI;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared._VG.VGUI;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 ice cream vat. See <see cref="VgIcecreamVatComponent"/>.</summary>
public sealed class VgIcecreamVatSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgGrinderSystem _grinder = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string Icecream = "VgFoodIcecream";
    private const string Sprinkles = "sprinkles";
    private const string Nutriment = "Nutriment";
    private const string Food = VgGrownSystem.Solution;

    private static readonly string[] NamePrefixes = { "Mr. ", "Mrs. ", "Super ", "Happy ", "Whippy " };
    private static readonly string[] NameWords = { "Whippy", "Slappy", "Creamy", "Dippy", "Swirly", "Swirl" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgIcecreamVatComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgIcecreamVatComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgIcecreamVatComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgIcecreamVatComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgIcecreamVatComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgIcecreamVatComponent, EntInsertedIntoContainerMessage>((uid, comp, _) => UpdateUi((uid, comp)));
        SubscribeLocalEvent<VgIcecreamVatComponent, EntRemovedFromContainerMessage>((uid, comp, _) => UpdateUi((uid, comp)));

        SubscribeLocalEvent<VgIcecreamComponent, MapInitEvent>((uid, comp, _) => UpdateColor((uid, comp)));
        SubscribeLocalEvent<VgIcecreamComponent, SolutionChangedEvent>((Entity<VgIcecreamComponent> ent, ref SolutionChangedEvent _) => UpdateColor(ent));
    }

    /// <summary>vg13 New(): a random soda and liqueur, and 51 of each.</summary>
    private void OnMapInit(Entity<VgIcecreamVatComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.BeakerSlot);
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var vat, out _))
            return;

        var stock = new List<string> { _random.Pick(ent.Comp.Sodas), _random.Pick(ent.Comp.Alcohols) };
        stock.AddRange(ent.Comp.Stock);
        foreach (var id in stock)
        {
            var temperature = id == "Ice" ? 273.15f : 293.15f;
            _solutions.TryAddReagent(vat.Value, id, FixedPoint2.New(ent.Comp.StockAmount), out _, temperature);
        }
    }

    private ContainerSlot BeakerSlot(Entity<VgIcecreamVatComponent> ent) =>
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.BeakerSlot);

    public EntityUid? Beaker(Entity<VgIcecreamVatComponent> ent) => BeakerSlot(ent).ContainedEntity;

    private Entity<SolutionComponent>? Solution(EntityUid uid, string name) =>
        _solutions.TryGetSolution(uid, name, out var soln, out _) ? soln : null;

    private Entity<SolutionComponent>? BeakerSolution(Entity<VgIcecreamVatComponent> ent)
    {
        if (Beaker(ent) is not { } beaker)
            return null;
        return _solutions.EnumerateSolutions(beaker).Select(s => (Entity<SolutionComponent>?) s.Solution).FirstOrDefault();
    }

    private bool IsIcecream(EntityUid uid)
    {
        var id = MetaData(uid).EntityPrototype?.ID;
        return id == Icecream || id != null && _proto.EnumerateAllParents<EntityPrototype>(id).Any(p => p.id == Icecream);
    }

    /// <summary>vg13 takeIngredient(): a small beaker goes in; ice cream gets sprinkles.</summary>
    private void OnInteractUsing(Entity<VgIcecreamVatComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        if (_grinder.IsGlassware(args.Used))
        {
            args.Handled = true;
            if (Beaker(ent) != null)
            {
                _vgPopup.Self(user, Loc.GetString("vg-icecream-has-beaker", ("machine", ent.Owner)), null);
                return;
            }
            if (_grinder.WClass(args.Used) > 2)
            {
                _vgPopup.Self(user, Loc.GetString("vg-icecream-too-big", ("item", args.Used)), null);
                return;
            }
            if (_container.Insert(args.Used, BeakerSlot(ent)))
                _vgPopup.Self(user, Loc.GetString("vg-cook-add", ("item", args.Used), ("machine", ent.Owner)), null);
            return;
        }

        if (!IsIcecream(args.Used))
            return;
        args.Handled = true;
        AddSprinkles(ent, args.Used, user);
    }

    public bool AddSprinkles(Entity<VgIcecreamVatComponent> ent, EntityUid icecream, EntityUid? user)
    {
        var name = Name(icecream);
        if (Solution(icecream, Food) is not { } food || food.Comp.Solution.ContainsPrototype(Sprinkles) ||
            Solution(ent, ent.Comp.Solution) is not { } vat || !vat.Comp.Solution.ContainsPrototype(Sprinkles))
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-icecream-already-sprinkled", ("item", name)), null);
            return false;
        }

        Move(vat, food, Sprinkles, 1);
        _meta.SetEntityName(icecream, Loc.GetString("vg-icecream-with-sprinkles", ("name", name)));
        _meta.SetEntityDescription(icecream, Loc.GetString("vg-icecream-sprinkles-desc", ("desc", MetaData(icecream).EntityDescription)));
        if (user != null)
            _vgPopup.Self(user.Value, Loc.GetString("vg-icecream-add-sprinkles", ("item", name)), null);
        return true;
    }

    private void OnInteractHand(Entity<VgIcecreamVatComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        _vgui.Open(ent, args.User);
    }

    /// <summary>vg13 Topic(): the link's name is the action; add and remove carry a reagent id and amount (0 for all).</summary>
    private void OnVgUiAction(Entity<VgIcecreamVatComponent> ent, ref VgUiActionEvent args)
    {
        if (!Enum.TryParse<VgIcecreamVatAction>(args.Action, true, out var action)
            || !_interaction.InRangeUnobstructed(args.Actor, ent.Owner))
            return;
        args.TryGetString("id", out var reagent);
        args.TryGetFloat("amount", out var amount);
        Act(ent, action, reagent, amount, args.Actor);
    }

    public void Act(Entity<VgIcecreamVatComponent> ent, VgIcecreamVatAction action, string? reagent, float amount, EntityUid? user)
    {
        if (Solution(ent, ent.Comp.Solution) is not { } vat || Solution(ent, ent.Comp.ToAdd) is not { } toAdd)
            return;
        var beaker = BeakerSolution(ent);

        switch (action)
        {
            // vg13 "add": a reagent the vat has goes back into the vat, anything else into the ice cream.
            case VgIcecreamVatAction.Add when beaker != null && reagent != null && amount >= 0:
                Move(beaker.Value, vat.Comp.Solution.ContainsPrototype(reagent) ? vat : toAdd, reagent, amount);
                break;

            // vg13 "remove": only works for reagents the vat also has.
            case VgIcecreamVatAction.Remove when reagent != null && amount >= 0 && vat.Comp.Solution.ContainsPrototype(reagent):
                Move(toAdd, beaker ?? vat, reagent, amount);
                break;

            // vg13 "eject": what's queued for the ice cream goes into the beaker, which comes out.
            case VgIcecreamVatAction.Eject when Beaker(ent) is { } beakerUid:
                if (beaker != null)
                {
                    foreach (var r in toAdd.Comp.Solution.Contents.ToArray())
                    {
                        Move(toAdd, beaker.Value, r.Reagent.Prototype, 0);
                    }
                }
                _container.Remove(beakerUid, BeakerSlot(ent), destination: Transform(ent).Coordinates);
                break;

            case VgIcecreamVatAction.Soda:
            case VgIcecreamVatAction.Alcohol:
            case VgIcecreamVatAction.Cream:
            case VgIcecreamVatAction.Ice:
                Synthesize(ent, vat, toAdd, action, user);
                break;

            case VgIcecreamVatAction.Cup:
            case VgIcecreamVatAction.Cone:
                Dispense(ent, vat, toAdd, action == VgIcecreamVatAction.Cup, user);
                break;
        }
    }

    /// <summary>vg13 "synthcond": 5 units of the vat's soda, alcohol, cream or ice, if it has 6.</summary>
    private void Synthesize(Entity<VgIcecreamVatComponent> ent, Entity<SolutionComponent> vat, Entity<SolutionComponent> toAdd,
        VgIcecreamVatAction action, EntityUid? user)
    {
        var solution = vat.Comp.Solution;
        string? id = action switch
        {
            VgIcecreamVatAction.Soda => ent.Comp.Sodas.FirstOrDefault(solution.ContainsPrototype),
            VgIcecreamVatAction.Alcohol => ent.Comp.Alcohols.FirstOrDefault(solution.ContainsPrototype),
            VgIcecreamVatAction.Cream => "Cream",
            _ => "Ice",
        };

        if (id == null || solution.GetTotalPrototypeQuantity(id) < 6)
        {
            if (user != null)
            {
                var name = id != null && _proto.TryIndex<ReagentPrototype>(id, out var proto) ? proto.LocalizedName : string.Empty;
                _vgPopup.Self(user.Value, Loc.GetString("vg-icecream-not-enough", ("machine", ent.Owner), ("reagent", name)), null);
            }
            return;
        }

        Move(vat, toAdd, id, 5);
    }

    /// <summary>vg13 "createcup"/"createcone": 5 nutriment makes one, named and filled with what's queued.</summary>
    private void Dispense(Entity<VgIcecreamVatComponent> ent, Entity<SolutionComponent> vat, Entity<SolutionComponent> toAdd,
        bool cup, EntityUid? user)
    {
        if (vat.Comp.Solution.GetTotalPrototypeQuantity(Nutriment) < 5)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-icecream-no-nutriment"), null);
            return;
        }

        _solutions.RemoveReagent(vat, Nutriment, FixedPoint2.New(5));
        var icecream = Spawn(cup ? ent.Comp.Cup : ent.Comp.Cone, _transform.GetMapCoordinates(ent));

        var name = string.Concat(_random.Pick(NamePrefixes), _random.Pick(NameWords));
        if (toAdd.Comp.Solution.GetPrimaryReagentId() is { } primary && _proto.TryIndex<ReagentPrototype>(primary.Prototype, out var master))
            name += " " + master.LocalizedName;
        _meta.SetEntityName(icecream, $"{name} {Name(icecream)}");

        if (Solution(icecream, Food) is { } food)
        {
            foreach (var r in toAdd.Comp.Solution.Contents.ToArray())
            {
                Move(toAdd, food, r.Reagent.Prototype, 0);
            }
        }
        _solutions.RemoveAllSolution(toAdd);
    }

    /// <summary>vg13 trans_id_to(): up to <paramref name="amount"/> (0 for all) of one reagent, as much as fits.</summary>
    private void Move(Entity<SolutionComponent> from, Entity<SolutionComponent> to, string reagent, float amount)
    {
        var have = from.Comp.Solution.GetTotalPrototypeQuantity(reagent);
        var wanted = amount <= 0 ? have : FixedPoint2.New(amount);
        var moved = FixedPoint2.Min(FixedPoint2.Min(wanted, have), to.Comp.Solution.AvailableVolume);
        if (moved <= 0)
            return;
        var temperature = from.Comp.Solution.Temperature;
        moved = _solutions.RemoveReagent(from, reagent, moved);
        _solutions.TryAddReagent(to, reagent, moved, out _, temperature);
    }

    private List<object> List(Entity<SolutionComponent>? soln)
    {
        if (soln == null)
            return new();
        return soln.Value.Comp.Solution.Contents
            .Select(r => (object) new
            {
                Id = (string) r.Reagent.Prototype,
                Name = _proto.TryIndex<ReagentPrototype>(r.Reagent.Prototype, out var p) ? p.LocalizedName : (string) r.Reagent.Prototype,
                Volume = MathF.Round(r.Quantity.Float(), 2),
            })
            .ToList();
    }

    private void UpdateUi(Entity<VgIcecreamVatComponent> ent)
    {
        _vgui.Update(ent);
    }

    private void OnVgUiData(Entity<VgIcecreamVatComponent> ent, ref VgUiDataEvent args)
    {
        var toAdd = Solution(ent, ent.Comp.ToAdd);
        args.Data = new
        {
            HasBeaker = Beaker(ent) != null,
            Beaker = List(BeakerSolution(ent)),
            ToAdd = List(toAdd),
            ToAddVolume = toAdd?.Comp.Solution.Volume.Float() ?? 0,
            Vat = List(Solution(ent, ent.Comp.Solution)),
        };
    }

    /// <summary>vg13 icecream update_icon(): the filling is the colour of its reagents.</summary>
    private void UpdateColor(Entity<VgIcecreamComponent> ent)
    {
        if (Solution(ent, Food) is not { } food)
            return;
        var color = food.Comp.Solution.GetColor(_proto);
        if (color == ent.Comp.Color)
            return;
        ent.Comp.Color = color;
        Dirty(ent);
    }
}
