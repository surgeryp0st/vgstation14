using Content.Shared._VG.Chat;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13 mop afterattack() and clean(): a wet mop used on a mess cleans its whole tile, for one unit of what the mop
///     holds; a dry one doesn't. Soap scrubs out one mess (soap.dm), and cleanbots clean up after it (cleanbot.dm).
/// </summary>
public sealed class VgCleanableSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCleanableComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCleanableComponent, ActivateInWorldEvent>(OnActivate);
    }

    private static readonly ProtoId<TagPrototype> SoapTag = "Soap";

    /// <summary>
    ///     vg13 cleanbot clean(): a cleanbot (handless, with a mop built in) that reaches a mess cleans its tile.
    /// </summary>
    private void OnActivate(Entity<VgCleanableComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || HasComp<HandsComponent>(args.User) || !HasComp<AbsorbentComponent>(args.User))
            return;

        args.Handled = true;
        Clean(Transform(ent).Coordinates);
    }

    private void OnInteractUsing(Entity<VgCleanableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // vg13 soap afterattack(): "You scrub the X out."
        if (_tag.HasTag(args.Used, SoapTag))
        {
            args.Handled = true;
            _vgPopup.Self(args.User, VgHtml.ToMarkup(Loc.GetString("vg-soap-scrub", ("target", VgHtml.Escape(Name(ent))))), null);
            QueueDel(ent);
            return;
        }

        if (!TryComp<AbsorbentComponent>(args.Used, out var mop))
            return;

        args.Handled = true;
        if (!_solutions.TryGetSolution(args.Used, mop.SolutionName, out var soln, out var solution) || solution.Volume < 1)
        {
            _vgPopup.Self(args.User, VgHtml.ToMarkup(Loc.GetString("vg-mop-dry")), null);
            return;
        }

        _vgPopup.Visible(args.User,
            VgHtml.ToMarkup(Loc.GetString("vg-mop-cleans-others", ("user", VgHtml.Escape(Name(args.User))))),
            VgHtml.ToMarkup(Loc.GetString("vg-mop-cleans-self")),
            null);
        Clean(Transform(ent).Coordinates);
        _solutions.SplitSolution(soln.Value, 1);
    }

    /// <summary>vg13 clean(): every mess on the tile at <paramref name="coords"/> goes.</summary>
    public void Clean(EntityCoordinates coords)
    {
        if (_transform.GetGrid(coords) is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var tile = _map.TileIndicesFor(grid, gridComp, coords);
        foreach (var uid in _lookup.GetLocalEntitiesIntersecting(grid, tile, 0f))
        {
            if (HasComp<VgCleanableComponent>(uid))
                QueueDel(uid);
        }
    }
}
