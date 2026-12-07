// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Drinks;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Item;
using Content.Shared.NameModifier.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Drinks;

/// <summary>
///     vg13 drinkingglass.dm update_icon(): a drinking glass or mug takes the name and description of the drink in it.
///     The sprite is the client's (VgDrinkingGlassVisualsSystem), from what the solution already tells it.
/// </summary>
public sealed class VgDrinkingGlassSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private NameModifierSystem _names = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private static readonly ProtoId<ReagentPrototype> Ice = "Ice";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDrinkingGlassComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgDrinkingGlassComponent, SolutionChangedEvent>(OnSolutionChanged);
        SubscribeLocalEvent<VgDrinkingGlassComponent, RefreshNameModifiersEvent>(OnRefreshName);
    }

    private void OnMapInit(Entity<VgDrinkingGlassComponent> ent, ref MapInitEvent args)
    {
        Refresh(ent);
    }

    private void OnSolutionChanged(Entity<VgDrinkingGlassComponent> ent, ref SolutionChangedEvent args)
    {
        Refresh(ent);
    }

    private void Refresh(Entity<VgDrinkingGlassComponent> ent)
    {
        var comp = ent.Comp;
        if (!_solutions.TryGetSolution(ent.Owner, comp.Solution, out _, out var solution))
            return;

        var primary = solution.Volume > 0 ? solution.GetPrimaryReagentId()?.Prototype : null;
        if (primary == null || !_proto.TryIndex<ReagentPrototype>(primary, out var reagent))
        {
            if (comp.Current == null)
                return;
            comp.Current = null;
            comp.CurrentName = null;
            _meta.SetEntityDescription(ent, Prototype(ent)?.Description ?? string.Empty);
            _item.SetHeldPrefix(ent, comp.EmptyState);
            _names.RefreshNameModifiers(ent.Owner);
            return;
        }

        _proto.TryIndex<VgGlassPrototype>(primary, out var glass);
        var name = comp.Mug ? glass?.MugName : glass?.Name;
        var desc = comp.Mug ? glass?.MugDesc : glass?.Desc;

        // vg13: "glass of [R.name]" and the reagent's description where the reagent names no glass of its own.
        name ??= Loc.GetString(comp.Mug ? "vg-drinking-glass-mug-of" : "vg-drinking-glass-glass-of",
            ("reagent", reagent.LocalizedName));
        if (!comp.Mug && primary != Ice && solution.ContainsPrototype(Ice))
            name = Loc.GetString("vg-drinking-glass-on-the-rocks", ("name", name));

        comp.CurrentName = name;
        if (comp.Current != primary)
        {
            comp.Current = primary;
            _meta.SetEntityDescription(ent, desc ?? reagent.LocalizedDescription);
            // vg13: mugs have no in-hand sprites of their drinks.
            if (!comp.Mug)
                _item.SetHeldPrefix(ent, glass?.Held ?? comp.PlainState);
        }
        _names.RefreshNameModifiers(ent.Owner);
    }

    private void OnRefreshName(Entity<VgDrinkingGlassComponent> ent, ref RefreshNameModifiersEvent args)
    {
        if (ent.Comp.CurrentName is { } name)
            args.AddModifier("vg-drinking-glass-name", priority: -1, ("name", name));
    }
}
