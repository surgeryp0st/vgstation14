// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Maps;
using Content.Shared.Parallax;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Engine;

/// <summary>
///     vg13's supermatter cascade OverlayAndAmbientSet(): every space turf gets the animated end01 overlay over the
///     space, which the cascade's parallax (VgCascade) has turned #0066FF. Drawn on the space tiles in view of a map
///     whose parallax is the cascade's.
/// </summary>
public sealed partial class VgCascadeOverlay : Overlay
{
    public const string Parallax = "VgCascade";
    private static readonly ResPath Rsi = new("/Textures/_VG/turf/space.rsi");

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    private readonly SharedMapSystem _maps;
    private readonly SharedTransformSystem _transform;
    private List<Entity<MapGridComponent>> _grids = new();
    private RSI.State? _state;
    private float _length;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public VgCascadeOverlay()
    {
        IoCManager.InjectDependencies(this);
        _maps = _entities.System<SharedMapSystem>();
        _transform = _entities.System<SharedTransformSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        var map = _maps.GetMapOrInvalid(args.MapId);
        return _entities.TryGetComponent<ParallaxComponent>(map, out var parallax) && parallax.Parallax == Parallax;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_state == null)
        {
            if (!_cache.GetResource<RSIResource>(Rsi).RSI.TryGetState("end01", out var state))
                return;
            _state = state;
            _length = 0;
            foreach (var delay in state.GetDelays())
            {
                _length += delay;
            }
        }

        var texture = Frame(_state, (float) (_timing.RealTime.TotalSeconds % _length));
        var handle = args.WorldHandle;
        _grids.Clear();
        _maps.FindGridsIntersecting(args.MapId, args.WorldBounds, ref _grids);
        foreach (var grid in _grids)
        {
            handle.SetTransform(_transform.GetWorldMatrix(grid));
            foreach (var tile in _maps.GetTilesIntersecting(grid, grid.Comp, args.WorldBounds, ignoreEmpty: false))
            {
                if (!tile.Tile.IsEmpty && !((ContentTileDefinition) _tiles[tile.Tile.TypeId]).MapAtmosphere)
                    continue;
                handle.DrawTextureRect(texture, Box2.FromDimensions(tile.GridIndices, grid.Comp.TileSizeVector));
            }
        }
        handle.SetTransform(System.Numerics.Matrix3x2.Identity);
    }

    private static Texture Frame(RSI.State state, float time)
    {
        var delays = state.GetDelays();
        for (var i = 0; i < delays.Length; i++)
        {
            if (time < delays[i])
                return state.GetFrame(RsiDirection.South, i);
            time -= delays[i];
        }
        return state.GetFrame(RsiDirection.South, 0);
    }
}

/// <summary>Adds <see cref="VgCascadeOverlay"/>.</summary>
public sealed partial class VgCascadeOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new VgCascadeOverlay());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<VgCascadeOverlay>();
    }
}
