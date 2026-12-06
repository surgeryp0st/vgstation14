using System.Numerics;
using Content.Shared._VG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._VG.View;

/// <summary>
///     BYOND's view instead of SS14's field of view. BYOND works out, from the tile you stand on, which tiles you can
///     see: every one is either seen or black, walls (opaque turfs) are seen and nothing behind them is, nothing
///     further than the view range (vg13's 15x15 screen: 7 tiles) is, and it changes when you step onto another tile,
///     not as you slide. SS14 draws soft shadows cast from the eye's exact position, which slide around with the
///     camera instead.
/// </summary>
/// <remarks>
///     <para>
///         Only the drawing changes: the engine's field of view is turned off on the client's eye, while the mob's
///         <see cref="EyeComponent.DrawFov"/> stays on, so examining and other line-of-sight checks still stop at
///         walls. What's out of sight isn't drawn: black tiles over the world (<see cref="VgViewOverlay"/>), and no
///         chat bubbles or popups (<see cref="Seen(MapCoordinates)"/>).
///     </para>
///     <para>
///         Sight spreads outwards from the mob's tile, one ring of tiles at a time: a tile is seen if the tile next
///         to it on the way back to the mob is seen and not opaque (for a tile off the straight and diagonal lines,
///         either of the two tiles that way will do). Opaque tiles are seen themselves but hide what's behind them,
///         and a diagonal gap between two opaque tiles can't be seen through. Looking through a doorway this shows
///         BYOND's widening cone of tiles. BYOND's own algorithm isn't published; this follows its behaviour.
///     </para>
///     <para>
///         Tiles are those of the grid the mob is on (world-aligned ones in space); a tile is opaque if any grid has
///         a wall at its centre, so a docked shuttle's walls block sight too.
///     </para>
///     <para>
///         The view follows the mob as it's drawn (its glide, and its own predicted steps), not the tile the server
///         has it on: between two tiles it's the view from each, blended by how far along the glide the mob is
///         (<see cref="Darkness"/>), so the view slides with the mob instead of snapping a tile at a time.
///     </para>
/// </remarks>
public sealed class VgViewSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    ///     Never work further out than this many tiles.
    /// </summary>
    private const int MaxRange = 48;

    private bool _enabled;
    private int _viewRange;
    private bool _overriding;
    private VgViewOverlay _overlay = default!;
    private EntityQuery<OccluderComponent> _occluders;

    private bool[] _seen = Array.Empty<bool>();
    private sbyte[] _opaque = Array.Empty<sbyte>();

    /// <summary>The view from the tile the mob glides towards, and how far it has got there (0 for none).</summary>
    private bool[] _nextSeen = Array.Empty<bool>();
    private sbyte[] _nextOpaque = Array.Empty<sbyte>();
    private Vector2i _next;
    private float _blend;
    private List<Entity<MapGridComponent>> _grids = new();
    private EntityUid? _originGrid;

    /// <summary>
    ///     Whether BYOND's view is drawn for the local eye this frame.
    /// </summary>
    public bool Active { get; private set; }

    /// <summary>
    ///     This frame's view: tiles in the frame of <see cref="Frame"/> (local to world), of <see cref="TileSize"/>,
    ///     <see cref="Range"/> tiles around <see cref="Origin"/> on <see cref="MapId"/>.
    /// </summary>
    public Matrix3x2 Frame { get; private set; } = Matrix3x2.Identity;

    public float TileSize { get; private set; } = 1;
    public Vector2i Origin { get; private set; }
    public int Range { get; private set; }
    public MapId MapId { get; private set; }

    /// <summary>
    ///     vg13's screen: the view range around where the camera is drawn this frame (in <see cref="Frame"/>), so its
    ///     edge glides with the camera like the edge of BYOND's screen instead of stepping a row at a time. Null for no
    ///     range limit.
    /// </summary>
    public Box2? ViewBox { get; private set; }

    private int? _boxRange;

    /// <summary>
    ///     The view range around where this eye is drawn, in <see cref="Frame"/>: asked again when drawing, so the edge
    ///     is exactly where the camera is that frame (the camera still moves after this system's update).
    /// </summary>
    public Box2? CameraBox(IEye eye)
    {
        if (_boxRange is not { } range || !Matrix3x2.Invert(Frame, out var toFrame))
            return null;

        var camera = Vector2.Transform(eye.Position.Position + eye.Offset, toFrame);
        var half = (range + 0.5f) * TileSize;
        return Box2.CenteredAround(camera, new Vector2(half * 2, half * 2));
    }

    public override void Initialize()
    {
        base.Initialize();

        _occluders = GetEntityQuery<OccluderComponent>();
        UpdatesAfter.Add(typeof(Content.Client._VG.Movement.VgGlideSystem));
        _overlay = new VgViewOverlay(this);
        _overlays.AddOverlay(_overlay);
        Subs.CVar(_cfg, VgCCVars.ByondView, value => _enabled = value, true);
        Subs.CVar(_cfg, VgCCVars.ViewRange, value => _viewRange = value, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    /// <summary>
    ///     Whether this eye has a field of view, SS14's or BYOND's: for code that used to ask
    ///     <see cref="IEye.DrawFov"/> (the context menu's line-of-sight checks).
    /// </summary>
    public bool FovOn(IEye eye)
    {
        return eye.DrawFov || Active && eye == _eye.CurrentEye;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        EyeComponent? eyeComp = null;
        Active = _enabled && _player.LocalEntity is { } local && TryComp(local, out eyeComp) && eyeComp.DrawFov &&
                 eyeComp.Eye == _eye.CurrentEye;

        if (Active)
        {
            _eye.CurrentEye.DrawFov = false;
            _overriding = true;
            Active = Compute((_player.LocalEntity!.Value, eyeComp!));
        }
        else if (_overriding)
        {
            _overriding = false;
            if (eyeComp != null)
            {
                var eye = eyeComp.Eye;
                eye.DrawFov = eyeComp.DrawFov;
            }
        }
    }

    /// <summary>
    ///     Whether this spot is on a tile the local mob can see (always, while BYOND's view is off).
    /// </summary>
    public bool Seen(MapCoordinates coords)
    {
        if (!Active)
            return true;

        if (coords.MapId != MapId || !Matrix3x2.Invert(Frame, out var inv))
            return false;

        var local = Vector2.Transform(coords.Position, inv);
        if (ViewBox is { } box && !box.Contains(local))
            return false;

        return SeenTile(new Vector2i((int) MathF.Floor(local.X / TileSize), (int) MathF.Floor(local.Y / TileSize)));
    }

    public bool Seen(EntityUid uid)
    {
        return !Active || Seen(_transform.GetMapCoordinates(uid));
    }

    /// <summary>
    ///     Whether this tile (in <see cref="Frame"/>) is seen.
    /// </summary>
    public bool SeenTile(Vector2i tile)
    {
        return Darkness(tile) < 0.5f;
    }

    /// <summary>
    ///     How dark this tile (in <see cref="Frame"/>) is drawn: 0 seen, 1 unseen, in between while the mob glides
    ///     from a tile it's seen from to one it isn't (or back).
    /// </summary>
    public float Darkness(Vector2i tile)
    {
        var dark = SeenFrom(_seen, Origin, tile) ? 0f : 1f;
        if (_blend <= 0)
            return dark;

        var nextDark = SeenFrom(_nextSeen, _next, tile) ? 0f : 1f;
        return dark + (nextDark - dark) * _blend;
    }

    private bool SeenFrom(bool[] seen, Vector2i origin, Vector2i tile)
    {
        var dx = tile.X - origin.X;
        var dy = tile.Y - origin.Y;
        return Math.Abs(dx) <= Range && Math.Abs(dy) <= Range && seen[Index(dx, dy)];
    }

    private int Index(int dx, int dy)
    {
        return (dx + Range) * (Range * 2 + 1) + dy + Range;
    }

    /// <summary>
    ///     Works out what's seen from where the mob is drawn (what it stands in, if it's in a locker): from the tile
    ///     it's on, and while it glides, the next one too.
    /// </summary>
    private bool Compute(Entity<EyeComponent> eye)
    {
        var viewer = eye.Comp.Target ?? eye.Owner;
        var coords = _transform.GetMapCoordinates(viewer);
        if (coords.MapId == MapId.Nullspace)
            return false;

        // Where it's drawn: its glide (the slide, or its own predicted steps) is a world offset from its position.
        if (TryComp<Content.Shared._VG.Movement.VgGlideComponent>(viewer, out var glide))
            coords = new MapCoordinates(coords.Position + glide.WorldOffset, coords.MapId);

        MapId = coords.MapId;
        _originGrid = Transform(viewer).GridUid;
        if (_originGrid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var gridComp))
        {
            Frame = _transform.GetWorldMatrix(gridUid);
            TileSize = gridComp.TileSize;
        }
        else
        {
            _originGrid = null;
            Frame = Matrix3x2.Identity;
            TileSize = 1;
        }

        // Between the centres of two neighbouring tiles: the one behind and the one ahead, and how far along. A glide
        // is along one axis; off-centre on both (a correction), the nearer tile on the lesser one.
        Matrix3x2.Invert(Frame, out var toFrame);
        var centres = Vector2.Transform(coords.Position, toFrame) / TileSize - new Vector2(0.5f, 0.5f);
        var floor = new Vector2((float) Math.Floor(centres.X), (float) Math.Floor(centres.Y));
        var frac = centres - floor;
        var horizontal = MathF.Min(frac.X, 1 - frac.X) >= MathF.Min(frac.Y, 1 - frac.Y);
        Origin = new Vector2i((int) floor.X, (int) floor.Y);
        float along;
        Vector2i step;
        if (horizontal)
        {
            Origin += new Vector2i(0, frac.Y >= 0.5f ? 1 : 0);
            along = frac.X;
            step = new Vector2i(1, 0);
        }
        else
        {
            Origin += new Vector2i(frac.X >= 0.5f ? 1 : 0, 0);
            along = frac.Y;
            step = new Vector2i(0, 1);
        }

        _next = Origin + step;
        _blend = along < 0.001f ? 0 : along > 0.999f ? 1 : along;
        if (_blend >= 1)
        {
            Origin = _next;
            _blend = 0;
        }

        // vg13's view (wider while zoomed out, as vg13's scopes widen it), or as far as the screen reaches.
        int range;
        if (_viewRange > 0)
        {
            var zoom = MathF.Max(_eye.CurrentEye.Zoom.X, _eye.CurrentEye.Zoom.Y);
            range = (int) MathF.Round(_viewRange * MathF.Max(1, zoom));
        }
        else
        {
            Matrix3x2.Invert(Frame, out var inv);
            var screen = inv.TransformBox(_eye.GetWorldViewbounds());
            range = 0;
            foreach (var corner in new[] { screen.BottomLeft, screen.TopRight })
            {
                range = Math.Max(range, Math.Abs((int) MathF.Floor(corner.X / TileSize) - Origin.X));
                range = Math.Max(range, Math.Abs((int) MathF.Floor(corner.Y / TileSize) - Origin.Y));
            }
        }

        // Two rings more than the range, for the rows coming into view while the camera glides behind the mob.
        Range = Math.Min(_viewRange > 0 ? range + 2 : range, MaxRange);
        _boxRange = _viewRange > 0 ? range : null;
        ViewBox = CameraBox(_eye.CurrentEye);

        _grids.Clear();
        var reach = (Range + 1) * TileSize * 1.5f;
        var centre = Vector2.Transform((Origin + new Vector2(0.5f, 0.5f)) * TileSize, Frame);
        _map.FindGridsIntersecting(MapId, Box2.CenteredAround(centre, new Vector2(reach * 2, reach * 2)), ref _grids, approx: true);

        var size = Range * 2 + 1;
        if (_seen.Length < size * size)
        {
            _seen = new bool[size * size];
            _opaque = new sbyte[size * size];
            _nextSeen = new bool[size * size];
            _nextOpaque = new sbyte[size * size];
        }

        Spread(Origin, _seen, _opaque);
        if (_blend > 0)
            Spread(_next, _nextSeen, _nextOpaque);

        return true;
    }

    // What Spread is working on.
    private Vector2i _from;
    private bool[] _spreadSeen = Array.Empty<bool>();
    private sbyte[] _spreadOpaque = Array.Empty<sbyte>();

    /// <summary>
    ///     Works out what's seen from one tile, into these arrays.
    /// </summary>
    private void Spread(Vector2i from, bool[] seenInto, sbyte[] opaqueInto)
    {
        _from = from;
        _spreadSeen = seenInto;
        _spreadOpaque = opaqueInto;
        var size = Range * 2 + 1;
        Array.Clear(seenInto, 0, size * size);
        Array.Clear(opaqueInto, 0, size * size);

        var _seen = seenInto;
        _seen[Index(0, 0)] = true;
        for (var d = 1; d <= Range; d++)
        {
            for (var dx = -d; dx <= d; dx++)
            {
                for (var dy = -d; dy <= d; dy++)
                {
                    if (Math.Abs(dx) != d && Math.Abs(dy) != d)
                        continue;

                    var sx = Math.Sign(dx);
                    var sy = Math.Sign(dy);
                    var ax = Math.Abs(dx);
                    var ay = Math.Abs(dy);
                    bool seen;
                    if (ax == ay)
                    {
                        // Diagonal: through the diagonal tile, unless both tiles beside the gap are opaque.
                        seen = SeesPast(dx - sx, dy - sy) && (Clear(dx - sx, dy) || Clear(dx, dy - sy));
                    }
                    else if (ax > ay)
                    {
                        seen = SeesPast(dx - sx, dy) || dy != 0 && SeesPast(dx - sx, dy - sy);
                    }
                    else
                    {
                        seen = SeesPast(dx, dy - sy) || dx != 0 && SeesPast(dx - sx, dy - sy);
                    }

                    _seen[Index(dx, dy)] = seen;
                }
            }
        }
    }

    private bool SeesPast(int dx, int dy)
    {
        return _spreadSeen[Index(dx, dy)] && Clear(dx, dy);
    }

    private bool Clear(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
            return true;

        var i = Index(dx, dy);
        if (_spreadOpaque[i] == 0)
            _spreadOpaque[i] = (sbyte) (Opaque(_from + new Vector2i(dx, dy)) ? 2 : 1);
        return _spreadOpaque[i] == 1;
    }

    /// <summary>
    ///     An opaque turf: something anchored on any grid at the tile's centre blocks sight (walls, closed airlocks).
    /// </summary>
    private bool Opaque(Vector2i tile)
    {
        var centre = Vector2.Transform((tile + new Vector2(0.5f, 0.5f)) * TileSize, Frame);
        foreach (var grid in _grids)
        {
            Vector2i gridTile;
            if (grid.Owner == _originGrid)
            {
                gridTile = tile;
            }
            else
            {
                var local = Vector2.Transform(centre, _transform.GetInvWorldMatrix(grid.Owner));
                gridTile = new Vector2i((int) MathF.Floor(local.X / grid.Comp.TileSize),
                    (int) MathF.Floor(local.Y / grid.Comp.TileSize));
            }

            var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid.Comp, gridTile);
            while (anchored.MoveNext(out var uid))
            {
                if (_occluders.TryComp(uid, out var occluder) && occluder.Enabled)
                    return true;
            }
        }

        return false;
    }
}
