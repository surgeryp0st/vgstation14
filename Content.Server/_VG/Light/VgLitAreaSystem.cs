// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Areas;
using Content.Shared._VG.CCVar;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Light;

/// <summary>
///     vg13's areas with dynamic_lighting = 0: always fully lit, whatever lights are there. On SS14's lighting that
///     is a tile without a roof under a lit sky (vg13's space is always lit too, see SpaceLightSystem), so a converted
///     grid with such an area gets a roof of its own that leaves the area's tiles open.
/// </summary>
public sealed class VgLitAreaSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private VgAreaSystem _areas = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private SharedRoofSystem _roof = default!;

    /// <summary>vg13 area paths with dynamic_lighting = 0; their subtypes inherit it.</summary>
    private static readonly string[] Lit =
    {
        "/area/dojo", "/area/timevoid", "/area/shuttle/thunderdome", "/area/start", "/area/centcom",
        "/area/syndicate_mothership", "/area/tdome", "/area/wizard_station", "/area/holodeck",
    };

    /// <summary>Subtypes that set dynamic_lighting back to 1.</summary>
    private static readonly string[] Unlit =
    {
        "/area/centcom/specops", "/area/centcom/striketeam", "/area/centcom/ert",
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAreaMapComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgAreaMapComponent, TileChangedEvent>(OnTileChanged);
    }

    /// <summary>vg13 area.dynamic_lighting == 0.</summary>
    public static bool AlwaysLit(VgArea? area)
    {
        return area != null && Under(area.Path, Lit) && !Under(area.Path, Unlit);
    }

    private static bool Under(string path, string[] parents)
    {
        foreach (var parent in parents)
        {
            if (path == parent || path.StartsWith(parent + "/"))
                return true;
        }
        return false;
    }

    private void OnMapInit(Entity<VgAreaMapComponent> ent, ref MapInitEvent args)
    {
        if (!_cfg.GetCVar(VgCCVars.ByondLighting) || !TryComp<MapGridComponent>(ent, out var grid))
            return;

        // Grids without such an area keep SS14's roof over everything.
        var lit = new HashSet<Vector2i>();
        var tiles = new List<Vector2i>();
        foreach (var tile in _map.GetAllTiles(ent, grid))
        {
            tiles.Add(tile.GridIndices);
            if (AlwaysLit(_areas.GetArea((ent, ent.Comp), tile.GridIndices)))
                lit.Add(tile.GridIndices);
        }
        if (lit.Count == 0)
            return;

        RemComp<ImplicitRoofComponent>(ent);
        var roof = EnsureComp<RoofComponent>(ent);
        foreach (var tile in tiles)
        {
            _roof.SetRoof((ent, grid, roof), tile, !lit.Contains(tile));
        }
    }

    /// <summary>A tile built later is under the roof like the rest.</summary>
    private void OnTileChanged(Entity<VgAreaMapComponent> ent, ref TileChangedEvent args)
    {
        if (!TryComp<RoofComponent>(ent, out var roof) || HasComp<ImplicitRoofComponent>(ent))
            return;

        foreach (var change in args.Changes)
        {
            // Built where there was nothing, or on a z-level's space (VgSpace, the space of a BYOND turf).
            if ((change.OldTile.IsEmpty || _tileDefs[change.OldTile.TypeId].ID == "VgSpace") && !change.NewTile.IsEmpty &&
                _tileDefs[change.NewTile.TypeId].ID != "VgSpace")
                _roof.SetRoof((ent, null, roof), change.GridIndices, !AlwaysLit(_areas.GetArea((ent, ent.Comp), change.GridIndices)));
        }
    }
}
