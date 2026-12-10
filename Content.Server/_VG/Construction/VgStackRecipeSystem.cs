using Content.Server._VG.DoAfter;
using Content.Server.Stack;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Construction;

/// <summary>
///     vg13's stack recipes (code/game/objects/items/stacks/stack.dm list_recipes() and Topic(), stack_recipes.dm
///     build()): using a stack in hand opens its recipe list; a link makes the thing on the user's tile, after the
///     recipe's time, from the stack in their active hand.
/// </summary>
public sealed class VgStackRecipeSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgDoAfterSystem _vgDoAfter = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 list_recipes(): the multiplier links offered when more than one can be made.</summary>
    private static readonly int[] Multipliers = { 5, 10, 25 };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StackComponent, UseInHandEvent>(OnUseInHand);
        SubscribeNetworkEvent<VgStackRecipeClickEvent>(OnClick);
    }

    public VgStackRecipesPrototype? Recipes(StackComponent stack)
    {
        return _proto.TryIndex<VgStackRecipesPrototype>(stack.StackTypeId, out var recipes) ? recipes : null;
    }

    private void OnUseInHand(Entity<StackComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || Recipes(ent.Comp) is not { } recipes)
            return;
        args.Handled = true;
        Show(ent, args.User, recipes, -1);
    }

    private List<VgStackRecipe>? List(VgStackRecipesPrototype recipes, int sublist)
    {
        if (sublist < 0)
            return recipes.Recipes;
        return sublist < recipes.Recipes.Count ? recipes.Recipes[sublist].Recipes : null;
    }

    /// <summary>vg13 list_recipes().</summary>
    public void Show(Entity<StackComponent> stack, EntityUid user, VgStackRecipesPrototype recipes, int sublist)
    {
        if (!TryComp<ActorComponent>(user, out var actor) || List(recipes, sublist) is not { } list)
            return;

        var name = Name(stack);
        var count = _stacks.GetCount(stack.AsNullable());
        var plural = PluralName(stack.Comp);
        var page = new VgStackRecipesPageEvent
        {
            Stack = GetNetEntity(stack),
            Title = Loc.GetString("vg-stack-recipes-title", ("name", name)),
            Header = Loc.GetString("vg-stack-recipes-amount", ("name", name), ("amount", count)),
            Sublist = sublist,
        };

        for (var i = 0; i < list.Count; i++)
        {
            var recipe = list[i];
            if (recipe.Recipes != null)
            {
                page.Lines.Add(new VgStackRecipeLine
                {
                    Text = Loc.GetString("vg-stack-recipes-sublist", ("title", recipe.Title), ("cost", recipe.Cost),
                        ("unit", plural)),
                    Index = count >= recipe.Cost ? i : null,
                    IsSublist = true,
                });
                continue;
            }

            if (recipe.Result == null)
            {
                // A heading (vg13 puts text in the list as <b>) or a rule (null).
                page.Lines.Add(new VgStackRecipeLine { Text = recipe.Title == "" ? null : $"[bold]{recipe.Title}[/bold]" });
                continue;
            }

            var max = count / recipe.Cost;
            var line = new VgStackRecipeLine
            {
                Text = Loc.GetString("vg-stack-recipes-recipe", ("title", recipe.Title), ("amount", recipe.Amount),
                    ("cost", recipe.Cost), ("unit", plural)),
                Index = max > 0 ? i : null,
                Amount = recipe.Amount,
            };
            if (recipe.Max > 1 && max > 1)
            {
                max = Math.Min(max, recipe.Max / recipe.Amount);
                foreach (var n in Multipliers)
                {
                    if (max >= n)
                        line.Multipliers.Add(n);
                }
                if (Array.IndexOf(Multipliers, max) < 0)
                    line.Multipliers.Add(max);
            }
            page.Lines.Add(line);
        }

        RaiseNetworkEvent(page, actor.PlayerSession);
    }

    private string PluralName(StackComponent stack)
    {
        return Loc.GetString(_proto.Index(stack.StackTypeId).Name);
    }

    /// <summary>vg13 Topic(): the stack must be in the active hand of someone who can use it.</summary>
    private void OnClick(VgStackRecipeClickEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user ||
            !TryGetEntity(ev.Stack, out var uid) ||
            !TryComp<StackComponent>(uid, out var stack) ||
            _hands.GetActiveItem(user) != uid ||
            !_blocker.CanInteract(user, uid) ||
            Recipes(stack) is not { } recipes ||
            List(recipes, ev.Sublist) is not { } list ||
            ev.Index < 0 || ev.Index >= list.Count)
            return;

        var ent = (uid.Value, stack);
        if (!ev.Make)
        {
            if (list[ev.Index].Recipes != null)
                Show(ent, user, recipes, ev.Index);
            return;
        }

        Build(ent, user, list[ev.Index], Math.Max(1, ev.Multiplier), () => Show(ent, user, recipes, ev.Sublist));
    }

    /// <summary>vg13 /datum/stack_recipe/build().</summary>
    public void Build(Entity<StackComponent> stack, EntityUid user, VgStackRecipe recipe, int multiplier, Action? done = null)
    {
        if (recipe.Result is not { } result)
            return;
        multiplier = recipe.Max > 1 ? Math.Min(multiplier, Math.Max(1, recipe.Max / recipe.Amount)) : 1;

        var need = recipe.Cost * multiplier;
        if (_stacks.GetCount(stack.AsNullable()) < need)
        {
            _vgPopup.Self(user, Loc.GetString("vg-stack-recipes-not-enough", ("unit", PluralName(stack.Comp)),
                ("title", recipe.Title), ("count", recipe.Amount * multiplier)), null);
            return;
        }

        if (!CanBuildHere(user, recipe, result))
            return;

        var uid = stack.Owner;
        if (recipe.Time <= 0)
        {
            Finish(uid, user, recipe, result, multiplier);
            done?.Invoke();
            return;
        }

        _vgDoAfter.Start(user, recipe.Time, null, () =>
        {
            Finish(uid, user, recipe, result, multiplier);
            done?.Invoke();
        }, used: uid);
    }

    /// <summary>vg13 can_build_here().</summary>
    private bool CanBuildHere(EntityUid user, VgStackRecipe recipe, EntProtoId result)
    {
        var coords = Transform(user).Coordinates;
        if (recipe.OnFloor &&
            (_turf.GetTileRef(coords) is not { } tile || tile.Tile.IsEmpty || _turf.IsSpace(tile)))
        {
            _vgPopup.Self(user, Loc.GetString("vg-stack-recipes-on-floor", ("title", recipe.Title)), null);
            return false;
        }

        if (recipe.OnePerTurf)
        {
            foreach (var other in _turf.GetEntitiesInTile(coords, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries))
            {
                if (MetaData(other).EntityPrototype?.ID == result.Id)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-stack-recipes-one-per-turf", ("title", recipe.Title)), null);
                    return false;
                }
            }
        }

        return true;
    }

    private void Finish(EntityUid stackUid, EntityUid user, VgStackRecipe recipe, EntProtoId result, int multiplier)
    {
        if (!TryComp<StackComponent>(stackUid, out var stack) ||
            !_stacks.TryUse((stackUid, stack), recipe.Cost * multiplier) ||
            !CanBuildHere(user, recipe, result))
            return;

        // vg13 new result_type(user.loc): on the user's tile.
        var coords = _turf.GetTileRef(Transform(user).Coordinates) is { } tile
            ? _turf.GetTileCenter(tile)
            : Transform(user).Coordinates;
        var count = recipe.Max > 1 ? recipe.Amount * multiplier : 1;
        var direction = Transform(user).LocalRotation;
        if (_proto.Index(result).TryGetComponent<StackComponent>(out var resultStack, EntityManager.ComponentFactory))
        {
            var made = _stacks.SpawnAtPosition(count, resultStack.StackTypeId, coords);
            _hands.PickupOrDrop(user, made);
            return;
        }

        for (var i = 0; i < count; i++)
        {
            var made = Spawn(result, coords);
            // vg13 O.change_dir(user.dir); start_unanchored.
            _transform.SetLocalRotation(made, direction);
            if (recipe.Unanchored && Transform(made).Anchored)
                _transform.Unanchor(made);
        }
    }
}
