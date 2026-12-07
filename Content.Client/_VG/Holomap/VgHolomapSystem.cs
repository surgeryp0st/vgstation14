// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Holomap;
using Content.Shared._VG.WallMount;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._VG.Holomap;

/// <summary>
///     vg13's station holomap on the client: keeps the pictures the server sent, says which one is up
///     (<see cref="VgHolomapUIController"/> draws it), and puts the grid's small map on the screens of its wall
///     station maps.
/// </summary>
public sealed class VgHolomapSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly Dictionary<int, (Texture Texture, VgHolomapMarker[] Markers)> _pictures = new();
    private readonly Dictionary<EntityUid, Texture> _small = new();

    /// <summary>The map on screen, or the one fading out.</summary>
    public Texture? Picture { get; private set; }
    public VgHolomapMarker[] Markers { get; private set; } = Array.Empty<VgHolomapMarker>();
    public Vector2i? Cursor { get; private set; }
    public Vector2i[] Workplaces { get; private set; } = Array.Empty<Vector2i>();
    public bool Bogus { get; private set; }

    /// <summary>vg13 workplaceMarker: the workplace Find Workplace picked.</summary>
    public Vector2i? Workplace;

    public bool Shown { get; private set; }

    /// <summary>When it was put up or taken down, for the half second fade.</summary>
    public TimeSpan Changed { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<VgHolomapShowEvent>(OnShow);
        SubscribeNetworkEvent<VgHolomapCursorEvent>(ev => Cursor = ev.Cursor);
        SubscribeNetworkEvent<VgHolomapHideEvent>(_ => Hide());
        SubscribeLocalEvent<VgHolomapGridComponent, AfterAutoHandleStateEvent>(OnGridState);
        SubscribeLocalEvent<VgHolomapGridComponent, ComponentShutdown>((uid, _, _) => _small.Remove(uid));
        SubscribeLocalEvent<VgStationMapComponent, ComponentStartup>((uid, _, _) => ApplySmall(uid));
    }

    private void OnShow(VgHolomapShowEvent ev)
    {
        if (!ev.Bogus && ev.Pixels != null && ev.Palette != null)
            _pictures[ev.Id] = (Unpack(ev.Pixels, ev.Palette), ev.Markers ?? Array.Empty<VgHolomapMarker>());

        Bogus = ev.Bogus || !_pictures.ContainsKey(ev.Id);
        Picture = null;
        Markers = Array.Empty<VgHolomapMarker>();
        if (!Bogus)
            (Picture, Markers) = _pictures[ev.Id];
        Cursor = Bogus ? null : ev.Cursor;
        Workplaces = Bogus ? Array.Empty<Vector2i>() : ev.Workplaces;
        Workplace = null;
        if (!Shown)
            Changed = _timing.RealTime;
        Shown = true;
    }

    private void Hide()
    {
        if (!Shown)
            return;
        Shown = false;
        Changed = _timing.RealTime;
    }

    private Texture Unpack(byte[] packed, Color[] palette)
    {
        const int size = VgHolomap.Size;
        var colors = new Rgba32[palette.Length];
        for (var i = 0; i < palette.Length; i++)
        {
            colors[i] = new Rgba32(palette[i].RByte, palette[i].GByte, palette[i].BByte, palette[i].AByte);
        }

        var pixels = new Rgba32[size * size];
        var at = 0;
        for (var i = 0; i + 2 < packed.Length; i += 3)
        {
            var color = packed[i] < colors.Length ? colors[packed[i]] : default;
            var run = packed[i + 1] | packed[i + 2] << 8;
            for (var n = 0; n < run && at < pixels.Length; n++)
            {
                pixels[at++] = color;
            }
        }

        var texture = _clyde.CreateBlankTexture<Rgba32>((size, size), "vg-holomap");
        texture.SetSubImage((0, 0), (size, size), new ReadOnlySpan<Rgba32>(pixels));
        return texture;
    }

    #region The small map on a wall station map's screen

    private void OnGridState(Entity<VgHolomapGridComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        const int size = VgHolomap.SmallSize;
        var bytes = ent.Comp.Small;
        if (bytes.Length != size * size * 4)
            return;

        var pixels = new Rgba32[size * size];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Rgba32(bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]);
        }
        var texture = _clyde.CreateBlankTexture<Rgba32>((size, size), "vg-holomap-small");
        texture.SetSubImage((0, 0), (size, size), new ReadOnlySpan<Rgba32>(pixels));
        _small[ent] = texture;

        var maps = EntityQueryEnumerator<VgStationMapComponent, TransformComponent>();
        while (maps.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ent.Owner)
                ApplySmall(uid);
        }
    }

    /// <summary>vg13 update_icon(): small_station_map, turned with the map's dir.</summary>
    private void ApplySmall(EntityUid uid)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) || Transform(uid).GridUid is not { } grid
            || !_small.TryGetValue(grid, out var texture)
            || !_sprite.LayerMapTryGet((uid, sprite), VgStationMapLayers.Small, out var layer, false))
        {
            return;
        }

        // vg13 turns the north-facing picture a quarter clockwise for each of east, south and west.
        var facing = TryComp<VgPixelOffsetComponent>(uid, out var offset) && offset.Pixels.LengthSquared() > 0
            ? offset.Pixels.ToWorldAngle().GetCardinalDir()
            : Direction.North;
        var turn = facing switch
        {
            Direction.East => Angle.FromDegrees(-90),
            Direction.South => Angle.FromDegrees(180),
            Direction.West => Angle.FromDegrees(90),
            _ => Angle.Zero,
        };
        _sprite.LayerSetTexture((uid, sprite), layer, texture);
        _sprite.LayerSetRotation((uid, sprite), layer, turn);
    }

    #endregion
}
