using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 dipping: a FOOD_DIPPABLE snack used on an open container takes a unit of it, eaten with the next bite
///     (snacks.dm afterattack()); dipping sauces put 3 units of sauce into a snack (food.dm dipping_sauce); and the basket
///     of tortilla chips to dip.
/// </summary>
public sealed class VgDippingSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public static readonly ProtoId<ReagentPrototype> DippingSauce = "dippingsauce";
    private const string FoodSolution = "food";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFoodComponent, AfterInteractEvent>(OnFoodAfterInteract);
        SubscribeLocalEvent<VgDipComponent, IngestedEvent>(OnDipIngested);
        SubscribeLocalEvent<VgDipComponent, ExaminedEvent>(OnDipExamined);

        SubscribeLocalEvent<VgDippingSauceComponent, MapInitEvent>(OnSauceMapInit);
        SubscribeLocalEvent<VgDippingSauceComponent, InteractUsingEvent>(OnSauceInteractUsing);

        SubscribeLocalEvent<VgChipBasketComponent, MapInitEvent>(OnBasketMapInit);
        SubscribeLocalEvent<VgChipBasketComponent, InteractHandEvent>(OnBasketInteractHand);
        SubscribeLocalEvent<VgChipBasketComponent, InteractUsingEvent>(OnBasketInteractUsing);
        SubscribeLocalEvent<VgChipBasketComponent, EntRemovedFromContainerMessage>((uid, comp, _) => UpdateBasket((uid, comp)));
        SubscribeLocalEvent<VgChipBasketComponent, EntInsertedIntoContainerMessage>((uid, comp, _) => UpdateBasket((uid, comp)));
    }

    private string MasterReagent(Content.Shared.Chemistry.Components.Solution solution) =>
        solution.GetPrimaryReagentId() is { } id && _proto.TryIndex<ReagentPrototype>(id.Prototype, out var proto)
            ? proto.LocalizedName
            : Loc.GetString("vg-dip-no-reagents");

    // ---------------------------------------------------------------- dipping a snack in a container

    private void OnFoodAfterInteract(Entity<VgFoodComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || target == ent.Owner ||
            (ent.Comp.Flags & VgFoodFlags.Dippable) == 0 ||
            !_solutions.TryGetDrainableSolution(target, out var soln, out var solution) || _openable.IsClosed(target))
        {
            return;
        }

        args.Handled = TryDip(ent, target, soln.Value, solution, args.User);
    }

    public bool TryDip(EntityUid food, EntityUid container, Entity<Content.Shared.Chemistry.Components.SolutionComponent> soln,
        Content.Shared.Chemistry.Components.Solution solution, EntityUid user)
    {
        var dip = EnsureComp<VgDipComponent>(food);
        if (dip.Dip.Volume > 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-dip-already", ("food", food), ("reagent", MasterReagent(dip.Dip))), null);
            return true;
        }

        if (solution.Volume <= 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-dip-empty", ("container", container)), null);
            return true;
        }

        dip.Dip.AddSolution(_solutions.SplitSolution(soln, FixedPoint2.New(1)), _proto);
        _vgPopup.Self(user, Loc.GetString("vg-dip-dipped", ("food", food), ("reagent", MasterReagent(dip.Dip)), ("container", container)), null);
        return true;
    }

    /// <summary>vg13 consume(): the dip goes down with the bite.</summary>
    private void OnDipIngested(Entity<VgDipComponent> ent, ref IngestedEvent args)
    {
        if (ent.Comp.Dip.Volume <= 0)
            return;
        args.Split.AddSolution(ent.Comp.Dip.SplitSolution(ent.Comp.Dip.Volume), _proto);
    }

    private void OnDipExamined(Entity<VgDipComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Dip.Volume > 0)
            args.PushMarkup(Loc.GetString("vg-dip-examine", ("food", ent.Owner), ("reagent", MasterReagent(ent.Comp.Dip))));
    }

    // ---------------------------------------------------------------- dipping sauces

    private void OnSauceMapInit(Entity<VgDippingSauceComponent> ent, ref MapInitEvent args) => UpdateSauce(ent);

    private bool HasSauce(Entity<VgDippingSauceComponent> ent) =>
        _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution) &&
        solution.GetReagentQuantity(new ReagentId(DippingSauce, null)) > 0;

    /// <summary>vg13 update_icon(): out of sauce, the rest is thrown out and it reads as empty.</summary>
    private void UpdateSauce(Entity<VgDippingSauceComponent> ent)
    {
        var has = HasSauce(ent);
        if (!has && _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _))
            _solutions.RemoveAllSolution(soln.Value);
        _appearance.SetData(ent, VgDippingSauceVisuals.Empty, !has);
        var desc = has ? Prototype(ent)?.Description : Loc.GetString("vg-dip-sauce-empty-desc");
        if (desc != null && desc != Description(ent))
            _meta.SetEntityDescription(ent, desc);
    }

    private void OnSauceInteractUsing(Entity<VgDippingSauceComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<VgFoodComponent>(args.Used))
            return;
        args.Handled = true;
        Dip(ent, args.Used, args.User);
    }

    public bool Dip(Entity<VgDippingSauceComponent> ent, EntityUid snack, EntityUid user)
    {
        if (!HasSauce(ent))
        {
            UpdateSauce(ent);
            _vgPopup.Self(user, Loc.GetString("vg-dip-sauce-out", ("sauce", ent.Owner)), null);
            return false;
        }

        if (!_solutions.TryGetSolution(snack, FoodSolution, out var snackSoln, out var snackSolution))
            return false;
        if (snackSolution.GetReagentQuantity(new ReagentId(DippingSauce, null)) > 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-dip-sauce-already", ("food", snack)), null);
            return false;
        }

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _))
            return false;
        var portion = _solutions.SplitSolution(soln.Value, FixedPoint2.New(ent.Comp.Amount));
        if (snackSolution.AvailableVolume < portion.Volume)
            _solutions.SetCapacity(snackSoln.Value, snackSolution.Volume + portion.Volume);
        _solutions.TryAddSolution(snackSoln.Value, portion);

        var message = Loc.GetString("vg-dip-sauce-dips", ("user", user), ("food", snack), ("sauce", ent.Owner));
        if (ent.Comp.DipMessage is { } dipMessage && _random.Prob(0.3f))
            message += " " + Loc.GetString(dipMessage);
        _vgPopup.Visible(user, message, message, null, Content.Shared.Popups.PopupType.Small);

        if (Prototype(snack)?.ID == "VgFoodTortillachip")
            _meta.SetEntityDescription(snack, Loc.GetString("vg-dip-tortillachip-desc"));
        UpdateSauce(ent);
        return true;
    }

    // ---------------------------------------------------------------- the chip basket

    private void OnBasketMapInit(Entity<VgChipBasketComponent> ent, ref MapInitEvent args)
    {
        var container = _container.EnsureContainer<Container>(ent, ent.Comp.Container);
        for (var i = 0; i < ent.Comp.StartingChips && container.ContainedEntities.Count < ent.Comp.Capacity; i++)
        {
            var chip = Spawn(ent.Comp.Chip, Transform(ent).Coordinates);
            _container.Insert(chip, container);
        }

        UpdateBasket(ent);
    }

    private void UpdateBasket(Entity<VgChipBasketComponent> ent)
    {
        var count = _container.TryGetContainer(ent, ent.Comp.Container, out var container) ? container.ContainedEntities.Count : 0;
        _appearance.SetData(ent, VgChipBasketVisuals.Fill,
            count > 5 ? VgChipBasketFill.Full : count > 0 ? VgChipBasketFill.Half : VgChipBasketFill.Empty);
    }

    /// <summary>vg13 attack_hand(): a chip at random, or, empty, the basket itself.</summary>
    private void OnBasketInteractHand(Entity<VgChipBasketComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !_container.TryGetContainer(ent, ent.Comp.Container, out var container) ||
            container.ContainedEntities.Count == 0)
        {
            return;
        }

        args.Handled = true;
        var chip = _random.Pick(container.ContainedEntities);
        _container.Remove(chip, container);
        _hands.PickupOrDrop(args.User, chip);
    }

    private void OnBasketInteractUsing(Entity<VgChipBasketComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || Prototype(args.Used)?.ID is not { } id || id != ent.Comp.Chip.Id)
            return;

        args.Handled = true;
        var container = _container.EnsureContainer<Container>(ent, ent.Comp.Container);
        if (container.ContainedEntities.Count >= ent.Comp.Capacity)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-chipbasket-full"), null);
            return;
        }

        _container.Insert(args.Used, container);
    }
}
