using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 customizables.dm: a snack put on bread, a bun, flat dough, spaghetti, a bowl or a plate starts a custom
///     dish, and more snacks go into it.
/// </summary>
public sealed class VgCustomizableSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgPlateSystem _plate = default!;
    [Dependency] private VgPanSystem _pan = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    /// <summary>vg13 global ingredientLimit.</summary>
    public const int IngredientLimit = 10;

    private const string SnackBase = "VgFoodBase";
    private const string Sandwich = "VgFoodCustomizableSandwich";
    private const string BreadSlice = "VgFoodBreadslice";
    private const string DefaultPlate = "fullycustom";
    private const string Devil = "VgFoodDevil";

    private static readonly string[] Refusals =
    {
        "vg-custom-refuse-1", "vg-custom-refuse-2", "vg-custom-refuse-3", "vg-custom-refuse-4",
        "vg-custom-refuse-5", "vg-custom-refuse-6", "vg-custom-refuse-7",
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCustomizableComponent, ComponentInit>((uid, comp, _) => _container.EnsureContainer<Container>(uid, comp.Container));
        SubscribeLocalEvent<VgCustomizableComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgCustomizableStarterComponent, InteractUsingEvent>(OnStarterInteractUsing);
        SubscribeLocalEvent<VgCustomizableComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnMapInit(Entity<VgCustomizableComponent> ent, ref MapInitEvent args)
    {
        UpdateName(ent);
    }

    private bool IsA(EntityUid uid, string type)
    {
        var id = MetaData(uid).EntityPrototype?.ID;
        return id == type || id != null && _proto.EnumerateAllParents<EntityPrototype>(id).Any(p => p.id == type);
    }

    /// <summary>vg13 istype(I, /obj/item/weapon/reagent_containers/food/snacks).</summary>
    public bool IsSnack(EntityUid uid) => HasComp<VgGrownComponent>(uid) || IsA(uid, SnackBase);

    /// <summary>vg13 handle_customizable_addition().</summary>
    private void OnStarterInteractUsing(Entity<VgCustomizableStarterComponent> ent, ref InteractUsingEvent args)
    {
        var snack = FromPan(args.Used);
        if (args.Handled || !IsSnack(snack))
            return;
        args.Handled = true;
        Start(ent, snack, args.User);
    }

    /// <summary>vg13 handle_customizable_addition() and plates: a frying pan offers what's on top of it.</summary>
    private EntityUid FromPan(EntityUid used) => _pan.Top(used) ?? used;

    public EntityUid? Start(Entity<VgCustomizableStarterComponent> ent, EntityUid snack, EntityUid user)
    {
        // A plate takes anything, even a custom dish (that isn't already on a plate); the rest won't nest food.
        var plate = _proto.Index(ent.Comp.Result).TryGetComponent<VgCustomizableComponent>(out var resultComp, Factory) && resultComp.FullyCustom;
        if (!plate && HasComp<VgCustomizableComponent>(snack))
        {
            Say(user, Loc.GetString("vg-custom-no-recursive"), null);
            return null;
        }

        if (plate && TryComp<VgCustomizableComponent>(snack, out var snackCustom) && snackCustom.FullyCustom)
        {
            Say(user, Loc.GetString("vg-custom-already-plated"), null);
            return null;
        }

        // vg13 try_to_put_on_plate(): the plate doesn't call after_consume.
        if (plate && IsA(snack, Devil))
        {
            Say(user, Loc.GetString("vg-custom-devil", ("snack", snack)), null);
            return null;
        }

        var dish = Spawn(ent.Comp.Result, _transform.GetMapCoordinates(ent));
        _transform.SetLocalRotation(dish, Transform(ent).LocalRotation);
        var custom = Comp<VgCustomizableComponent>(dish);
        if (!AddIngredient((dish, custom), snack, user))
        {
            QueueDel(dish);
            return null;
        }

        // vg13 try_to_put_on_plate(): on a stack, the top plate goes under it and the dish goes in your hands.
        if (TryComp<VgPlateComponent>(ent, out var plates) && _plate.UseTopPlate((ent, plates)))
        {
            _hands.PickupOrDrop(user, dish);
            return dish;
        }

        TransferReagents(ent, dish);
        QueueDel(ent);
        return dish;
    }

    private void OnInteractUsing(Entity<VgCustomizableComponent> ent, ref InteractUsingEvent args)
    {
        var used = FromPan(args.Used);
        if (args.Handled || !IsSnack(used))
            return;
        args.Handled = true;

        // vg13 sandwich attackby(): the first bread slice goes on top.
        if (!ent.Comp.AddTop && IsA(ent, Sandwich) && IsA(used, BreadSlice))
        {
            TransferReagents(used, ent);
            QueueDel(used);
            ent.Comp.AddTop = true;
            Dirty(ent);
            return;
        }

        AddIngredient(ent, used, args.User);
    }

    /// <summary>vg13 customizable attackby() with a snack.</summary>
    public bool AddIngredient(Entity<VgCustomizableComponent> ent, EntityUid snack, EntityUid? user)
    {
        var comp = ent.Comp;
        var contents = _container.EnsureContainer<Container>(ent, comp.Container);
        if (contents.Count >= comp.IngMax || contents.Count >= IngredientLimit)
        {
            Say(user, Loc.GetString("vg-custom-stuffed"), null);
            return false;
        }

        if (TryComp<VgCustomizableComponent>(snack, out var other))
        {
            if (comp.FullyCustom && other.FullyCustom)
            {
                Say(user, Loc.GetString("vg-custom-plates"), null);
                return false;
            }

            if (!comp.FullyCustom)
            {
                Say(user, Loc.GetString(_random.Pick(Refusals)), null);
                return false;
            }
        }

        var snackName = Name(snack);
        if (!_container.Insert(snack, contents))
            return false;
        TransferReagents(snack, ent, comp.Solution);
        comp.Names.Add(snackName);

        if (comp.FullyCustom)
        {
            comp.PlateState = CompOrNull<VgPlateIconComponent>(snack)?.State ?? DefaultPlate;
            comp.Fillings.Add(new VgCustomFilling { Proto = MetaData(snack).EntityPrototype?.ID, OffsetY = 3 });
            _meta.SetEntityDescription(ent, MetaData(snack).EntityDescription);
        }
        else
        {
            var color = FillingColor(snack).WithAlpha(comp.FillingAlpha);
            if (comp.Stack || comp.Fillings.Count == 0)
            {
                comp.Fillings.Add(new VgCustomFilling { Color = color, OffsetY = comp.Stack ? comp.Names.Count * 2 : 0 });
            }
            else
            {
                // vg13 BlendRGB(filling.color, newcolor, 1/ingredients.len)
                var filling = comp.Fillings[0];
                filling.Color = Color.InterpolateBetween(filling.Color, color, 1f / comp.Names.Count);
            }
        }

        Dirty(ent);
        UpdateName(ent);
        Say(user, Loc.GetString("vg-custom-add", ("item", snackName), ("dish", Name(ent))), null);
        return true;
    }

    private void Say(EntityUid? user, string message, EntityUid? predicting)
    {
        if (user != null)
            _vgPopup.Self(user.Value, message, predicting);
    }

    /// <summary>vg13 filling_color, or (where vg13 averages the sprite) a plain tint.</summary>
    private Color FillingColor(EntityUid snack)
    {
        if (TryComp<VgFoodComponent>(snack, out var food) && food.FillingColor != Color.White)
            return food.FillingColor;
        return Color.FromHex("#D8B880");
    }

    /// <summary>All of a snack's reagents (its food solution) go into the dish's solution, which grows to fit.</summary>
    public void TransferReagents(EntityUid from, EntityUid to, string toSolutionName = VgGrownSystem.Solution)
    {
        if (!_solutions.TryGetSolution(from, VgGrownSystem.Solution, out var fromSoln, out var fromSolution) ||
            !_solutions.TryGetSolution(to, toSolutionName, out var toSoln, out var toSolution))
        {
            return;
        }

        var space = toSolution.MaxVolume - toSolution.Volume;
        if (space < fromSolution.Volume)
            _solutions.SetCapacity(toSoln.Value, toSolution.MaxVolume + fromSolution.Volume - space);
        _solutions.TryAddSolution(toSoln.Value, _solutions.SplitSolution(fromSoln.Value, fromSolution.Volume));
    }

    /// <summary>vg13 updateName(): "a, b and c [name]", or just the ingredients for something on a plate.</summary>
    private void UpdateName(Entity<VgCustomizableComponent> ent)
    {
        var names = ent.Comp.Names;
        if (names.Count == 0)
            return;
        var joined = names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
        if (!ent.Comp.FullyCustom)
            joined = $"{joined} {MetaData(ent).EntityPrototype?.Name}";
        _meta.SetEntityName(ent, joined.Length >= 150 ? Loc.GetString("vg-custom-yummy") : joined);
    }
}
