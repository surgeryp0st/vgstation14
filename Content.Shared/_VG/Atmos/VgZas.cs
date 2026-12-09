using Content.Shared.Atmos;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     A vg13 ZAS zone (code/modules/ZAS/Zone.dm): tiles air reaches without crossing a door, sharing one mixture.
///     The server's AtmosphereSystem keeps it; each member tile's own mixture holds its share by volume, so code that
///     reads or writes a tile's air works unchanged and the zone pools what changed on its next update.
/// </summary>
public sealed class VgZone
{
    private static int _nextId = 1;

    public readonly int Id = _nextId++;
    public readonly EntityUid Grid;
    public readonly List<TileAtmosphere> Tiles = new();

    /// <summary>The zone's air: the sum of its tiles' mixtures, volume included.</summary>
    public readonly GasMixture Air = new(0f) { Temperature = Atmospherics.TCMB };

    /// <summary>Edges this zone is on, its own and other zones' (vg13 edges).</summary>
    public readonly List<VgZoneEdge> Edges = new();

    /// <summary>Tiles of this zone and the direction in which each opens onto a tile off the grid's simulation.</summary>
    public readonly List<(TileAtmosphere Tile, int Direction)> OutsideFaces = new();

    /// <summary>Erased: merged into another zone or rebuilt (vg13 invalid).</summary>
    public bool Invalid;

    /// <summary>Its air changed since it was last written to its tiles.</summary>
    public bool Changed;

    /// <summary>Its edges must be worked out again.</summary>
    public bool EdgesDirty = true;

    /// <summary>Per-tile moles and temperature the gas overlays last saw.</summary>
    public readonly float[] VisualMoles = new float[Atmospherics.AdjustedNumberOfGases];
    public float VisualTemperature;

    /// <summary>The air as last written to the tiles (totals), to tell whether a tile changed it since.</summary>
    public readonly float[] WrittenMoles = new float[Atmospherics.AdjustedNumberOfGases];
    public float WrittenEnergy;

    public VgZone(EntityUid grid)
    {
        Grid = grid;
    }

    public override string ToString() => $"Zone {Id}";
}

public enum VgZoneEdgeKind : byte
{
    /// <summary>Two zones of one grid (vg13 connection_edge/zone).</summary>
    Zone,

    /// <summary>Two zones on grids that touch, such as a docked shuttle and its station.</summary>
    Grid,

    /// <summary>A zone and space or a map's air (vg13 connection_edge/unsimulated).</summary>
    Outside,
}

/// <summary>
///     vg13 connection_edge (code/modules/ZAS/ConnectionGroup.dm): where a zone meets another zone or the outside, with
///     the number of tile connections that share air across it.
/// </summary>
public sealed class VgZoneEdge
{
    public VgZoneEdgeKind Kind;

    /// <summary>The zone that owns the edge and ticks it.</summary>
    public VgZone A = default!;

    public VgZone? B;

    /// <summary>The outside's air, for <see cref="VgZoneEdgeKind.Outside"/>.</summary>
    public GasMixture? Outside;

    /// <summary>What the edge leads to (the other zone, or a kind of outside air), to keep it asleep when rebuilt.</summary>
    public object Key = default!;

    /// <summary>The number of tile connections (vg13 coefficient).</summary>
    public int Coefficient;

    /// <summary>Connections with no door between (vg13 direct); any lets the two zones merge.</summary>
    public int Direct;

    public bool Sleeping;

    /// <summary>Tiles airflow blows toward: grid and tile of each connection (vg13 connecting_turfs).</summary>
    public readonly List<(EntityUid Grid, Vector2i Tile)> ConnectingTiles = new();
}
