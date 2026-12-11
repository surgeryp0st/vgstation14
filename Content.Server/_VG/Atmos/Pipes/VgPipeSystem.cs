using Content.Server._VG.Tools;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared._VG.Popups;
using Content.Shared.Atmos;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.SubFloor;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Atmos.Pipes;

/// <summary>
///     vg13 /obj/machinery/atmospherics attackby and /obj/item/pipe attackby (atmospherics.dm, pipe/construction.dm):
///     a loose pipe or device is wrenched down where it lies unless something on its layer already connects on one of
///     its sides, and a pipe must join something; a fastened one is unfastened in 4 s unless its air is more than
///     2 atmospheres above the room's. A loose one is the same entity, carried as vg13's fitting.
/// </summary>
public sealed partial class VgPipeSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private SharedSubFloorHideSystem _subFloor = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgPipeNetSystem _nets = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgToolUseSystem _tools = default!;

    /// <summary>vg13: 4 s to unfasten.</summary>
    private const float UnfastenSeconds = 4f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAtmosComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgAtmosComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<VgAtmosComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Pipe && ent.Comp.AlertPressure < float.MaxValue)
            args.PushMarkup(Loc.GetString("vg-pipe-rated", ("pipe", Name(ent)), ("pressure", MathF.Round(ent.Comp.AlertPressure))));
    }

    private void OnInteractUsing(Entity<VgAtmosComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Machine || !_tools.Is(args.Used, "Anchoring"))
            return;
        args.Handled = true;
        if (Transform(ent).Anchored)
            Unfasten(ent, args.User, args.Used);
        else
            Fasten(ent, args.User, args.Used);
    }

    /// <summary>vg13 /obj/item/pipe attackby(wrench).</summary>
    public bool Fasten(Entity<VgAtmosComponent> ent, EntityUid user, EntityUid tool)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;
        var tile = _maps.TileIndicesFor(grid, gridComp, xform.Coordinates);
        var mine = _nets.Ports(ent, ent.Comp);
        foreach (var other in _maps.GetAnchoredEntities(grid, gridComp, tile))
        {
            if (!TryComp<VgAtmosComponent>(other, out var otherComp))
                continue;
            if (ent.Comp.Layer != otherComp.Layer && !ent.Comp.AllLayers && !otherComp.AllLayers)
                continue;
            foreach (var side in _nets.Ports(other, otherComp))
            {
                if (Array.IndexOf(mine, side) < 0)
                    continue;
                _popup.Self(user, Loc.GetString("vg-pipe-connection-taken"), null);
                return false;
            }
        }

        // vg13 buildFrom(): below the floor if it was laid on plating.
        ent.Comp.Hidden = !_subFloor.HasFloorCover(grid, gridComp, tile);
        Dirty(ent);
        _transform.SetCoordinates(ent, _maps.GridTileToLocal(grid, gridComp, tile));
        _transform.AnchorEntity((ent, xform), (grid, gridComp));
        if (!xform.Anchored)
            return false;
        _nets.RebuildNow(grid);

        // vg13 pipe buildFrom(): a pipe section must connect to something.
        if (ent.Comp.Pipe && ent.Comp.Links.Count == 0)
        {
            _transform.Unanchor(ent, xform);
            _popup.Self(user, Loc.GetString("vg-pipe-nothing-to-connect"), null);
            return false;
        }

        _tools.Sound(tool, user);
        _popup.Self(user, Loc.GetString("vg-pipe-fastened", ("target", ent.Owner)), null);
        return true;
    }

    /// <summary>vg13 /obj/machinery/atmospherics attackby(wrench).</summary>
    private void Unfasten(Entity<VgAtmosComponent> ent, EntityUid user, EntityUid tool)
    {
        var xform = Transform(ent);
        if (ent.Comp.Hidden && xform.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var gridComp) &&
            _subFloor.HasFloorCover(grid, gridComp, _maps.TileIndicesFor(grid, gridComp, xform.Coordinates)))
        {
            _popup.Self(user, Loc.GetString("vg-pipe-plating-first"), null);
            return;
        }

        if (TooExerted(ent))
        {
            _popup.Self(user, Loc.GetString("vg-pipe-exerted", ("target", ent.Owner)), null);
            return;
        }

        _tools.Sound(tool, user);
        _popup.Self(user, Loc.GetString("vg-pipe-unfasten-start", ("target", ent.Owner)), null);
        var uid = ent.Owner;
        _tools.Use(user, tool, uid, UnfastenSeconds, () => Transform(uid).Anchored, () =>
        {
            _transform.Unanchor(uid);
            _tools.Say(user, uid, "vg-pipe-unfasten");
        });
    }

    /// <summary>vg13: the air inside is more than 2 atmospheres above the room's.</summary>
    private bool TooExerted(Entity<VgAtmosComponent> ent)
    {
        var inside = ent.Comp.Pipe ? _nets.PipeAir(ent) : ent.Comp.Air.Length > 0 ? ent.Comp.Air[0] : null;
        if (inside == null)
            return false;
        var outside = _atmos.GetContainingMixture(ent.Owner)?.Pressure ?? 0f;
        return inside.Pressure - outside > 2 * Atmospherics.OneAtmosphere;
    }
}
