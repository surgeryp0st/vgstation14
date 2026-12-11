using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 recipe.dm, shared by the microwave and the frying pan: which recipe a vessel's items and reagents make
///     (select_recipe()), making it (make_food()), the burned mess (fail()), and the contents list the two examine with.
/// </summary>
public sealed class VgRecipeSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private const string BadRecipe = "VgFoodBadrecipe";
    private const string CarpSliders = "VgFoodMultispawnerSliderCarp";
    private const string ToxicCarpSliders = "VgFoodMultispawnerSliderToxiccarp";

    /// <summary>vg13 COOKTEMP_READY: food comes out at 100 C at least.</summary>
    public const float CookTempReady = 373.15f;

    private readonly Dictionary<VgCookingMethod, Recipes> _byMethod = new();
    private readonly Dictionary<string, HashSet<string>> _ancestors = new();

    private sealed class Recipes
    {
        public List<VgRecipePrototype> List = new();
        public HashSet<string> Reagents = new();
        public HashSet<EntProtoId> Items = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<VgRecipePrototype>() && !args.WasModified<EntityPrototype>())
            return;
        _byMethod.Clear();
        _ancestors.Clear();
    }

    /// <summary>vg13 generate_available_recipes(flags): the recipes made with any of these methods, highest priority first.</summary>
    private Recipes For(VgCookingMethod methods)
    {
        if (_byMethod.TryGetValue(methods, out var recipes))
            return recipes;

        recipes = new Recipes
        {
            List = _proto.EnumeratePrototypes<VgRecipePrototype>()
                .Where(r => (r.CookableWith & methods) != 0)
                .OrderByDescending(r => r.Priority)
                .ThenBy(r => r.ID)
                .ToList(),
        };
        foreach (var recipe in recipes.List)
        {
            recipes.Items.UnionWith(recipe.Items);
            foreach (var r in recipe.Reagents)
                recipes.Reagents.UnionWith(r.Reagents.Select(x => x.Id));
        }

        _byMethod[methods] = recipes;
        return recipes;
    }

    public bool AcceptableReagent(VgCookingMethod methods, string reagent) => For(methods).Reagents.Contains(reagent);

    /// <summary>An ingredient of some recipe made this way.</summary>
    public bool AcceptableItem(VgCookingMethod methods, EntityUid item)
    {
        var ancestors = Ancestors(item);
        return For(methods).Items.Any(i => ancestors.Contains(i.Id));
    }

    /// <summary>The entity's prototype and every parent: vg13 istype().</summary>
    private HashSet<string> Ancestors(EntityUid uid)
    {
        var id = MetaData(uid).EntityPrototype?.ID;
        if (id == null)
            return new HashSet<string>();
        if (_ancestors.TryGetValue(id, out var set))
            return set;

        set = new HashSet<string> { id };
        foreach (var parent in _proto.EnumerateAllParents<EntityPrototype>(id))
            set.Add(parent.id);
        _ancestors[id] = set;
        return set;
    }

    public bool IsA(EntityUid uid, EntProtoId type) => Ancestors(uid).Contains(type.Id);

    /// <summary>vg13 check_reagents(): 1 exactly, 0 not enough, -1 too much.</summary>
    private static int CheckReagents(VgRecipePrototype recipe, Solution? available)
    {
        var result = 1;
        foreach (var required in recipe.Reagents)
        {
            var found = false;
            foreach (var id in required.Reagents)
            {
                var amount = available?.GetTotalPrototypeQuantity(id).Float() ?? 0;
                if (MathF.Abs(amount - required.Amount) < 0.1f)
                {
                    found = true;
                    if (amount > required.Amount)
                        result = -1;
                    break;
                }
            }

            if (!found)
                return 0;
        }

        if (recipe.Reagents.Count < (available?.Contents.Count ?? 0))
            return -1;
        return result;
    }

    /// <summary>vg13 check_items(): every item ticks off one the recipe wants.</summary>
    private int CheckItems(VgRecipePrototype recipe, IReadOnlyList<EntityUid> contents)
    {
        if (recipe.Items.Count == 0)
            return contents.Count > 0 ? -1 : 1;

        var result = 1;
        var checklist = recipe.Items.ToList();
        foreach (var item in contents)
        {
            var index = checklist.FindIndex(type => IsA(item, type));
            if (index >= 0)
                checklist.RemoveAt(index);
            else
                result = -1;
        }

        return checklist.Count > 0 ? 0 : result;
    }

    /// <summary>vg13 select_recipe(): what the contents make exactly; with several, the one with most items, then reagents.</summary>
    public VgRecipePrototype? Select(VgCookingMethod methods, Solution? reagents, IReadOnlyList<EntityUid> contents)
    {
        VgRecipePrototype? best = null;
        int items = 0, reagentCount = 0;
        foreach (var recipe in For(methods).List)
        {
            if (CheckReagents(recipe, reagents) != 1 || CheckItems(recipe, contents) != 1)
                continue;
            if (best == null || recipe.Items.Count > items || recipe.Items.Count == items && recipe.Reagents.Count > reagentCount)
            {
                best = recipe;
                items = recipe.Items.Count;
                reagentCount = recipe.Reagents.Count;
            }
        }

        return best;
    }

    /// <summary>
    ///     vg13 make_food(): the result, in the container, with every ingredient's reagents (minus the forbidden ones);
    ///     the vessel's own reagents are used up.
    /// </summary>
    public EntityUid MakeFood(VgRecipePrototype recipe, BaseContainer contents, Entity<SolutionComponent>? reagents, EntityCoordinates coords)
    {
        var ingredients = contents.ContainedEntities.ToList();
        var resultId = recipe.Result;
        // vg13 /datum/recipe/sliders/carp/make_food(): carp that still has its poison sacs makes toxic sliders.
        if (resultId == CarpSliders && ingredients.Any(HasComp<VgPoisonSacsComponent>))
            resultId = ToxicCarpSliders;
        var result = Spawn(resultId, coords);
        _container.Insert(result, contents);

        _solutions.TryGetSolution(result, VgGrownSystem.Solution, out var resultSoln, out var resultSolution);
        foreach (var item in ingredients)
        {
            if (resultSoln != null && _solutions.TryGetSolution(item, VgGrownSystem.Solution, out var soln, out var solution))
            {
                foreach (var forbidden in recipe.ReagentsForbidden)
                    _solutions.RemoveReagent(soln.Value, forbidden, solution.GetTotalPrototypeQuantity(forbidden));
                var split = _solutions.SplitSolution(soln.Value, solution.Volume);
                resultSolution!.MaxVolume = FixedPoint2.Max(resultSolution.MaxVolume, resultSolution.Volume + split.Volume);
                _solutions.TryAddSolution(resultSoln.Value, split);
            }
            _container.Remove(item, contents, force: true);
            QueueDel(item);
        }

        // vg13 clear_reagents(): what the recipe needed is used up.
        if (reagents != null)
            _solutions.RemoveAllSolution(reagents.Value);
        return result;
    }

    /// <summary>vg13 fail(): a burned mess of carbon, as much as there was stuff, and a tenth of that in toxin.</summary>
    public EntityUid Fail(BaseContainer contents, Entity<SolutionComponent>? reagents, EntityCoordinates coords)
    {
        var amount = 0f;
        foreach (var item in contents.ContainedEntities.ToList())
        {
            amount++;
            if (_solutions.TryGetSolution(item, VgGrownSystem.Solution, out _, out var solution) && solution.Contents.Count > 0)
            {
                var master = solution.GetPrimaryReagentId();
                if (master != null)
                    amount += solution.GetReagentQuantity(master.Value).Float();
            }
            _container.Remove(item, contents, force: true);
            QueueDel(item);
        }

        if (reagents != null)
            _solutions.RemoveAllSolution(reagents.Value);

        var mess = Spawn(BadRecipe, coords);
        _container.Insert(mess, contents);
        if (_solutions.TryGetSolution(mess, VgGrownSystem.Solution, out var messSoln, out var messSolution))
        {
            _solutions.RemoveAllSolution(messSoln.Value);
            messSolution.MaxVolume = FixedPoint2.Max(messSolution.MaxVolume, FixedPoint2.New(amount * 1.1f));
            _solutions.TryAddReagent(messSoln.Value, "Carbon", FixedPoint2.New(amount), out _);
            _solutions.TryAddReagent(messSoln.Value, "Toxin", FixedPoint2.New(amount / 10), out _);
            if (messSolution.Temperature < CookTempReady)
                _solutions.SetTemperature(messSoln.Value, CookTempReady);
        }

        return mess;
    }

    /// <summary>Food comes out at 100 C at least (vg13 COOKTEMP_READY).</summary>
    public void WarmUp(EntityUid item)
    {
        if (_solutions.TryGetSolution(item, VgGrownSystem.Solution, out var soln, out var solution) && solution.Temperature < CookTempReady)
            _solutions.SetTemperature(soln.Value, CookTempReady);
    }

    private static readonly (EntProtoId Type, string Key)[] Measures =
    {
        ("VgFoodMeat", "meat"),
        ("VgFoodMeatCarpmeat", "fish"),
        ("VgFoodEgg", "egg"),
        ("VgFoodTofu", "tofu"),
        ("VgFoodDonkpocket", "turnover"),
        ("VgProduceSoybeans", "soybean"),
        ("VgProduceGrapes", "grapes"),
        ("VgProduceGreengrapes", "greengrapes"),
    };

    private static string FormattedEscape(string s) => FormattedMessage.EscapeText(s);

    /// <summary>vg13 build_list_of_contents(): "Name: N things" a kind, then "Reagent: N units".</summary>
    public List<string> ContentsList(IEnumerable<EntityUid> contents, Solution? reagents)
    {
        var lines = new List<string>();
        foreach (var (name, amount) in ContentsEntries(contents, reagents))
        {
            lines.Add($"[bold]{FormattedEscape(name)}:[/bold] {FormattedEscape(amount)}");
        }
        return lines;
    }

    /// <summary>vg13 build_list_of_contents() as name and amount pairs ("Tomato", "2 tomatoes"), for windows.</summary>
    public List<(string Name, string Amount)> ContentsEntries(IEnumerable<EntityUid> contents, Solution? reagents)
    {
        var counts = new Dictionary<string, (int Count, string? One, string? Many)>();
        var order = new List<string>();
        foreach (var item in contents)
        {
            var name = Name(item);
            string? one = null, many = null;
            foreach (var (type, key) in Measures)
            {
                if (IsA(item, type))
                {
                    one = Loc.GetString($"vg-microwave-measure-{key}");
                    many = Loc.GetString($"vg-microwave-measure-{key}-plural");
                }
            }

            if (!counts.TryGetValue(name, out var entry))
                order.Add(name);
            counts[name] = (entry.Count + 1, one ?? entry.One, many ?? entry.Many);
        }

        var lines = new List<(string, string)>();
        foreach (var name in order)
        {
            var (n, one, many) = counts[name];
            var what = one == null ? (n == 1 ? name.ToLowerInvariant() : name.ToLowerInvariant() + "s") : n == 1 ? one : many!;
            lines.Add((char.ToUpperInvariant(name[0]) + name[1..], $"{n} {what}"));
        }

        if (reagents != null)
        {
            foreach (var reagent in reagents.Contents)
            {
                var id = reagent.Reagent.Prototype;
                var display = id == "CapsaicinOil" ? Loc.GetString("vg-microwave-hotsauce")
                    : id == "FrostOil" ? Loc.GetString("vg-microwave-coldsauce")
                    : _proto.TryIndex<ReagentPrototype>(id, out var proto) ? proto.LocalizedName : id;
                lines.Add((display, Loc.GetString("vg-microwave-units", ("units", reagent.Quantity))));
            }
        }

        return lines;
    }
}
