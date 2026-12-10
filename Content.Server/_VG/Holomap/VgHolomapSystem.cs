// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Areas;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Holomap;
using Content.Shared._VG.WallMount;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared._VG.Chat;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Content.Shared.Spawners.Components;
using Content.Shared.Wall;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Holomap;

/// <summary>
///     vg13's station holomap (code/modules/html_interface/map/station_map.dm, game/machinery/station_map.dm). The
///     picture of a grid is made once, the first time something needs it: walls, grilles and full windows as
///     obstacles, floor and catwalks as paths, tinted green, with vg13's area colours and area markers over them. Wall
///     station maps and the PDA's Station Holo-Map application put it on a mob's screen.
/// </summary>
public sealed class VgHolomapSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedVgChatLineSystem _chat = default!;
    [Dependency] private VgAreaSystem _areas = default!;

    // vg13 HOLOMAP_OBSTACLE and HOLOMAP_PATH, multiplied by the station map's #79ff79.
    private static readonly Color Obstacle = Color.FromHex("#79FF79DD");
    private static readonly Color Path = Color.FromHex("#306630" + "99");

    private const byte ClassNone = 0;
    private const byte ClassObstacle = 1;
    private const byte ClassPath = 2;

    /// <summary>What a prototype is on the holomap, by the SS14 prototype it descends from.</summary>
    private static readonly Dictionary<string, byte> Ancestors = new()
    {
        ["BaseWall"] = ClassObstacle, // rock and other wall turfs
        ["BaseAsteroidRock"] = ClassObstacle,
        ["Grille"] = ClassObstacle, // vg13 full_obstacles: grilles, fences, full windows
        ["BaseFenceMetal"] = ClassObstacle,
        ["BaseWindowStructure"] = ClassObstacle,
        ["Catwalk"] = ClassPath, // vg13 full_paths: catwalks, fence doors
        ["FenceMetalGate"] = ClassPath,
    };

    private readonly Dictionary<string, byte> _classes = new();
    private readonly Dictionary<EntityUid, Picture> _pictures = new();
    private int _nextId = 1;

    /// <summary>The holomap of one grid.</summary>
    private sealed class Picture
    {
        public int Id;
        public byte[] Pixels = Array.Empty<byte>();
        public Color[] Palette = Array.Empty<Color>();
        public VgHolomapMarker[] Markers = Array.Empty<VgHolomapMarker>();

        /// <summary>vg13 workplace_markers: where each job starts, as turfs.</summary>
        public Dictionary<string, List<Vector2i>> Workplaces = new();

        /// <summary>Who has the pixels already.</summary>
        public HashSet<ICommonSession> Sent = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _classes.Clear());
        SubscribeLocalEvent<VgHolomapGridComponent, ComponentShutdown>((uid, _, _) => _pictures.Remove(uid));
        SubscribeLocalEvent<VgStationMapComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgStationMapComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgStationMapComponent, ComponentShutdown>((uid, _, _) => HideSource(uid));
        SubscribeLocalEvent<VgHolomapWatcherComponent, ComponentShutdown>(OnWatcherShutdown);
        SubscribeLocalEvent<VgHolomapWatcherComponent, PlayerDetachedEvent>((uid, _, _) => Hide(uid));
        _player.PlayerStatusChanged += OnStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnStatusChanged;
    }

    private void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        // A client that comes back has lost its pictures.
        if (args.NewStatus is not (SessionStatus.Disconnected or SessionStatus.Connected))
            return;
        foreach (var picture in _pictures.Values)
        {
            picture.Sent.Remove(args.Session);
        }
    }

    #region Wall station maps

    /// <summary>vg13 generateHoloMinimaps() runs as the round starts; here the first station map of a grid asks.</summary>
    private void OnMapInit(Entity<VgStationMapComponent> ent, ref MapInitEvent args)
    {
        if (Transform(ent).GridUid is { } grid)
            PictureOf(grid);
    }

    /// <summary>The way a station map faces: toward the wall it is drawn on (vg13 dir), if the map says.</summary>
    private Direction? Facing(EntityUid map)
    {
        return TryComp<VgPixelOffsetComponent>(map, out var offset) && offset.Pixels.LengthSquared() > 0
            ? offset.Pixels.ToWorldAngle().GetCardinalDir()
            : null;
    }

    /// <summary>vg13 attack_hand().</summary>
    private void OnActivate(Entity<VgStationMapComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        var user = args.User;

        if (ent.Comp.Strategic)
        {
            ActivateStrategic(ent, user);
            return;
        }

        if (ent.Comp.Watcher is { } watcher && Exists(watcher) && CompOrNull<VgHolomapWatcherComponent>(watcher)?.Source == ent.Owner)
        {
            if (watcher != user)
                _chat.ToOne(user, "<span class='warning'>Someone else is currently watching the holomap.</span>", ChatChannel.Notifications);
            else
                Hide(user);
            return;
        }

        if (!_areas.TryGetTile(user, out var userGrid, out var userTile) || !_areas.TryGetTile(ent, out var grid, out var tile)
            || userGrid != grid || userTile != tile)
        {
            _chat.ToOne(user, $"<span class='warning'>You need to stand in front of the {VgHtml.Escape(Name(ent))}.</span>", ChatChannel.Notifications);
            return;
        }

        if (!_power.IsPowered(ent.Owner) || !Transform(ent).Anchored)
            return;

        // vg13 forced_zLevel aside, a wall map's cursor is its own turf.
        var picture = PictureOf(grid);
        ent.Comp.Watcher = user;
        Show(user, ent, grid, picture, Turf(grid, tile), JobOf(user));
        _chat.ToOne(user, picture == null
                ? "<span class='warning'>The holomap failed to initialize. This area of space cannot be mapped.</span>"
                : "<span class='notice'>A hologram of the station appears before your eyes.</span>",
            ChatChannel.Notifications);
    }

    /// <summary>vg13 /obj/machinery/station_map/strategic/attack_hand(): toggles the map for whoever uses it.</summary>
    private void ActivateStrategic(Entity<VgStationMapComponent> ent, EntityUid user)
    {
        if (IsWatching(user, ent))
        {
            Hide(user);
            return;
        }

        if (!_power.IsPowered(ent.Owner) || !Transform(ent).Anchored || !_areas.TryGetTile(ent, out var grid, out _))
            return;

        var picture = PictureOf(grid);
        if (picture == null)
        {
            _chat.ToOne(user, "<span class='notice'>It doesn't seem to be working.</span>", ChatChannel.Notifications);
            return;
        }

        Show(user, ent, grid, picture, null, null);
        _chat.ToOne(user, "<span class='notice'>A hologram of the station appears before your eyes.</span>", ChatChannel.Notifications);
    }

    /// <summary>vg13 strategic checkPosition(): within a tile of the table.</summary>
    private bool NearStrategic(EntityUid watcher, EntityUid source)
    {
        return _areas.TryGetTile(watcher, out var grid, out var tile) && _areas.TryGetTile(source, out var mapGrid, out var mapTile)
            && grid == mapGrid && Math.Max(Math.Abs(tile.X - mapTile.X), Math.Abs(tile.Y - mapTile.Y)) <= 1;
    }

    /// <summary>vg13 get_assignment(): the job on the ID the mob carries.</summary>
    private string? JobOf(EntityUid user)
    {
        return _idCard.TryFindIdCard(user, out var card) ? card.Comp.JobPrototype?.Id : null;
    }

    #endregion

    #region Showing

    /// <summary>
    ///     vg13 /obj/item/device/station_map/toggleHolomap(): a portable map (the PDA's application) shows the grid
    ///     its holder is on, the cursor following them. False where there is nothing to map (vg13 bogus).
    /// </summary>
    public bool ShowPortable(EntityUid source, EntityUid user)
    {
        Picture? picture = null;
        Vector2i? cursor = null;
        EntityUid? grid = null;
        if (_areas.TryGetTile(user, out var userGrid, out var tile))
        {
            grid = userGrid;
            picture = PictureOf(userGrid);
            cursor = Turf(userGrid, tile);
        }

        Show(user, source, grid, picture, cursor, null);
        return picture != null;
    }

    public bool IsWatching(EntityUid user, EntityUid source)
    {
        return TryComp<VgHolomapWatcherComponent>(user, out var watcher) && watcher.Source == source;
    }

    private void Show(EntityUid user, EntityUid source, EntityUid? grid, Picture? picture, Vector2i? cursor, string? job)
    {
        if (TryComp<VgHolomapWatcherComponent>(user, out var old) && old.Source != source)
            Release(old.Source, user);

        var watcher = EnsureComp<VgHolomapWatcherComponent>(user);
        watcher.Source = source;
        watcher.Cursor = cursor;
        watcher.Grid = grid;

        if (!_player.TryGetSessionByEntity(user, out var session))
            return;
        var ev = new VgHolomapShowEvent { Bogus = picture == null };
        if (picture != null)
        {
            ev.Id = picture.Id;
            ev.Cursor = cursor;
            if (picture.Sent.Add(session))
            {
                ev.Pixels = picture.Pixels;
                ev.Palette = picture.Palette;
                ev.Markers = picture.Markers;
            }
            if (job != null && picture.Workplaces.TryGetValue(job, out var workplaces))
                ev.Workplaces = workplaces.ToArray();
        }
        RaiseNetworkEvent(ev, session);
    }

    /// <summary>vg13 stopWatching().</summary>
    public void Hide(EntityUid user)
    {
        RemComp<VgHolomapWatcherComponent>(user);
    }

    /// <summary>Takes down the map something is showing.</summary>
    public void HideSource(EntityUid source)
    {
        var query = EntityQueryEnumerator<VgHolomapWatcherComponent>();
        while (query.MoveNext(out var uid, out var watcher))
        {
            if (watcher.Source == source)
                RemCompDeferred<VgHolomapWatcherComponent>(uid);
        }
    }

    private void OnWatcherShutdown(Entity<VgHolomapWatcherComponent> ent, ref ComponentShutdown args)
    {
        Release(ent.Comp.Source, ent);
        if (_player.TryGetSessionByEntity(ent, out var session))
            RaiseNetworkEvent(new VgHolomapHideEvent(), session);
    }

    private void Release(EntityUid source, EntityUid user)
    {
        if (TryComp<VgStationMapComponent>(source, out var map) && map.Watcher == user)
            map.Watcher = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<VgHolomapWatcherComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var watcher, out var xform))
        {
            var source = watcher.Source;
            if (TerminatingOrDeleted(source))
            {
                RemCompDeferred<VgHolomapWatcherComponent>(uid);
                continue;
            }

            if (TryComp<VgStationMapComponent>(source, out var stationMap) && stationMap.Strategic)
            {
                if (!_power.IsPowered(source) || !Transform(source).Anchored || !NearStrategic(uid, source))
                    RemCompDeferred<VgHolomapWatcherComponent>(uid);
                continue;
            }

            if (HasComp<VgStationMapComponent>(source))
            {
                // vg13 process() and checkPosition(): powered, and the watcher still on its turf, facing it.
                var facing = Facing(source);
                if (!_power.IsPowered(source) || !Transform(source).Anchored
                    || !_areas.TryGetTile(uid, out var grid, out var tile) || !_areas.TryGetTile(source, out var mapGrid, out var mapTile)
                    || grid != mapGrid || tile != mapTile
                    || facing != null && xform.LocalRotation.GetCardinalDir() != facing)
                {
                    RemCompDeferred<VgHolomapWatcherComponent>(uid);
                }
                continue;
            }

            // A portable map: vg13 dropped(), and update_holomap() as its holder moves.
            if (!_container.TryGetContainingContainer((source, null, null), out var container) || container.Owner != uid)
            {
                RemCompDeferred<VgHolomapWatcherComponent>(uid);
                continue;
            }

            Vector2i? cursor = null;
            EntityUid? onGrid = null;
            if (_areas.TryGetTile(uid, out var userGrid, out var userTile))
            {
                onGrid = userGrid;
                cursor = Turf(userGrid, userTile);
            }
            if (onGrid != watcher.Grid)
                ShowPortable(source, uid);
            else if (cursor != watcher.Cursor && cursor != null && _pictures.ContainsKey(userGrid))
            {
                watcher.Cursor = cursor;
                if (_player.TryGetSessionByEntity(uid, out var session))
                    RaiseNetworkEvent(new VgHolomapCursorEvent { Cursor = cursor.Value }, session);
            }
        }
    }

    #endregion

    #region The picture

    private Vector2i Turf(EntityUid grid, Vector2i tile)
    {
        return TryComp<VgAreaMapComponent>(grid, out var areas) ? _areas.Turf(areas, tile) : tile;
    }

    /// <summary>The grid's holomap, made on first use; null for a grid without vg13 areas (vg13: a z-level with no station map).</summary>
    private Picture? PictureOf(EntityUid grid)
    {
        if (_pictures.TryGetValue(grid, out var picture))
            return picture;
        if (!TryComp<VgAreaMapComponent>(grid, out var areas) || !TryComp<MapGridComponent>(grid, out var mapGrid))
            return null;
        return _pictures[grid] = Generate((grid, mapGrid, areas));
    }

    /// <summary>The grid's picture as it is sent to clients: palette, packed pixels (top row first) and markers.</summary>
    public bool TryGetPicture(EntityUid grid, out Color[] palette, out byte[] packed, out VgHolomapMarker[] markers)
    {
        var picture = PictureOf(grid);
        palette = picture?.Palette ?? Array.Empty<Color>();
        packed = picture?.Pixels ?? Array.Empty<byte>();
        markers = picture?.Markers ?? Array.Empty<VgHolomapMarker>();
        return picture != null;
    }

    private byte ClassOf(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return ClassNone;
        if (_classes.TryGetValue(proto.ID, out var known))
            return known;

        var result = ClassNone;
        foreach (var parent in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (!Ancestors.TryGetValue(parent.id, out var found))
                continue;
            // The nearest one decides (a fence gate is a fence).
            result = found;
            break;
        }
        return _classes[proto.ID] = result;
    }

    /// <summary>vg13 generateHoloMinimap(), generateMarkers() and generateStationMinimap() for one grid.</summary>
    private Picture Generate(Entity<MapGridComponent, VgAreaMapComponent> grid)
    {
        const int size = VgHolomap.Size;
        var areas = grid.Comp2;
        var height = _areas.Height(areas);

        // The palette: nothing, then each (class, area colour) pair in use.
        var palette = new List<Color> { Color.Transparent };
        var indexOf = new Dictionary<(byte, Color?), byte> { [(ClassNone, null)] = 0 };
        var pixels = new byte[size * size];
        var sumX = new Dictionary<VgArea, (long X, long Y, int Count)>();

        for (var gy = 0; gy < height; gy++)
        {
            for (var gx = 0; gx < areas.Width; gx++)
            {
                var tile = new Vector2i(gx, gy);
                if (_areas.GetArea((grid.Owner, areas), tile) is not { } area)
                    continue;
                var turf = _areas.Turf(areas, tile);
                if (area.HolomapMarker != null)
                {
                    var sum = sumX.GetValueOrDefault(area);
                    sumX[area] = (sum.X + turf.X, sum.Y + turf.Y, sum.Count + 1);
                }
                if (turf.X < 1 || turf.X > size || turf.Y < 1 || turf.Y > size)
                    continue;

                var cls = area.HolomapDraw == VgHolomapDraw.Empty ? ClassNone : ClassAt(grid, tile, area);
                if (cls == ClassNone && area.HolomapColor == null)
                    continue;

                var key = (cls, area.HolomapColor);
                if (!indexOf.TryGetValue(key, out var index))
                {
                    if (palette.Count > byte.MaxValue)
                        continue;
                    index = (byte) palette.Count;
                    indexOf[key] = index;
                    var under = cls switch { ClassObstacle => Obstacle, ClassPath => Path, _ => Color.Transparent };
                    palette.Add(area.HolomapColor is { } over ? Over(over, under) : under);
                }
                pixels[(size - turf.Y) * size + turf.X - 1] = index;
            }
        }

        var picture = new Picture { Id = _nextId++, Palette = palette.ToArray(), Pixels = Pack(pixels) };

        // vg13 generateMarkers(): an area's marker at the middle of its turfs (those the station map shows).
        picture.Markers = sumX
            .Where(a => a.Key.HolomapFilters.Contains(VgHolomapFilter.Station))
            .Select(a => new VgHolomapMarker(a.Key.HolomapMarker!, (int) (a.Value.X / a.Value.Count) - 9, (int) (a.Value.Y / a.Value.Count) - 9))
            .ToArray();

        // vg13 workplace_markers: one marker at the middle of a job's start landmarks, or all of them if they are
        // far apart.
        var starts = new Dictionary<string, List<Vector2i>>();
        var spawns = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (spawns.MoveNext(out var uid, out var spawn, out var xform))
        {
            if (spawn.Job is not { } job || xform.GridUid != grid.Owner || !_areas.TryGetTile(uid, out _, out var at))
                continue;
            if (!starts.TryGetValue(job.Id, out var list))
                starts[job.Id] = list = new List<Vector2i>();
            list.Add(_areas.Turf(areas, at));
        }
        foreach (var (job, list) in starts)
        {
            var first = list[0];
            if (list.Any(p => Math.Abs(first.X - p.X) + Math.Abs(first.Y - p.Y) > 50))
                picture.Workplaces[job] = list;
            else
                picture.Workplaces[job] = new List<Vector2i> { new(list.Sum(p => p.X) / list.Count, list.Sum(p => p.Y) / list.Count) };
        }

        var small = EnsureComp<VgHolomapGridComponent>(grid);
        small.Small = Shrink(pixels, picture.Palette);
        Dirty(grid.Owner, small);
        return picture;
    }

    /// <summary>What vg13 draws for a turf: an obstacle, a path or nothing.</summary>
    private byte ClassAt(Entity<MapGridComponent, VgAreaMapComponent> grid, Vector2i tile, VgArea area)
    {
        var wall = false;
        var obstacle = false;
        var path = false;
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid.Comp1, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<WallComponent>(uid.Value))
                wall = true;
            switch (ClassOf(uid.Value))
            {
                case ClassObstacle:
                    obstacle = true;
                    break;
                case ClassPath:
                    path = true;
                    break;
            }
        }

        // vg13 holomap_draw_override: a wall turf is FULL, a floor turf a PATH; space (and the lattice on it) nothing.
        var tileRef = _map.GetTileRef(grid, grid.Comp1, tile);
        var floor = !tileRef.Tile.IsEmpty && _tiles[tileRef.Tile.TypeId].ID is not ("Lattice" or "VgSpace");
        if (obstacle || wall || area.HolomapDraw == VgHolomapDraw.Full)
            return ClassObstacle;
        return path || floor ? ClassPath : ClassNone;
    }

    /// <summary>BYOND's ICON_OVERLAY of one colour over another.</summary>
    private static Color Over(Color top, Color under)
    {
        var alpha = top.A + under.A * (1 - top.A);
        if (alpha <= 0)
            return Color.Transparent;
        float Mix(float t, float u) => (t * top.A + u * under.A * (1 - top.A)) / alpha;
        return new Color(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B), alpha);
    }

    /// <summary>Runs of (palette index, count low byte, count high byte).</summary>
    private static byte[] Pack(byte[] pixels)
    {
        var packed = new List<byte>();
        var at = 0;
        while (at < pixels.Length)
        {
            var value = pixels[at];
            var run = 1;
            while (at + run < pixels.Length && pixels[at + run] == value && run < ushort.MaxValue)
            {
                run++;
            }
            packed.Add(value);
            packed.Add((byte) (run & 0xFF));
            packed.Add((byte) (run >> 8));
            at += run;
        }
        return packed.ToArray();
    }

    /// <summary>vg13 small_map: the picture scaled down to 32x32, each pixel the average of the block it covers.</summary>
    private static byte[] Shrink(byte[] pixels, Color[] palette)
    {
        const int small = VgHolomap.SmallSize;
        const int block = VgHolomap.Size / small;
        var result = new byte[small * small * 4];
        for (var sy = 0; sy < small; sy++)
        {
            for (var sx = 0; sx < small; sx++)
            {
                float r = 0, g = 0, b = 0, a = 0;
                for (var y = 0; y < block; y++)
                {
                    for (var x = 0; x < block; x++)
                    {
                        var color = palette[pixels[(sy * block + y) * VgHolomap.Size + sx * block + x]];
                        r += color.R * color.A;
                        g += color.G * color.A;
                        b += color.B * color.A;
                        a += color.A;
                    }
                }

                var at = (sy * small + sx) * 4;
                if (a <= 0)
                    continue;
                result[at] = (byte) MathF.Round(r / a * 255);
                result[at + 1] = (byte) MathF.Round(g / a * 255);
                result[at + 2] = (byte) MathF.Round(b / a * 255);
                result[at + 3] = (byte) MathF.Round(a / (block * block) * 255);
            }
        }
        return result;
    }

    #endregion
}
