// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Client.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Light;

/// <summary>
///     vg13's look for light (lighting_corner.dm, lighting_overlay.dm). vg13 works light out at the corners of tiles
///     and blends it across each tile between its four corners, and however many lights reach a corner, it is never
///     brighter than fully lit, so a lit room shows its sprites as they are drawn. SS14's engine lights every pixel,
///     blurs the result, casts soft shadows that cut across tiles, and adds lights up with no limit. This runs after
///     the engine has finished the viewport's light buffer and before it draws the world with it: one pass reads the
///     buffer at the corners of the tiles of the grid in view, caps each and blends between them, and a second puts
///     the result in the buffer's place. vg13's faint light on everything (its dark plane) and on the tile the mob
///     stands on in the dark (its self vision) are added in the same pass.
/// </summary>
public sealed class VgLightCapOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> CapShader = "VgLightCap";
    private static readonly ProtoId<ShaderPrototype> ApplyShader = "VgLightCapApply";

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ILightManager _light = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly OverlayResourceCache<CachedResources> _resources = new();
    private readonly ShaderInstance _cap;
    private readonly ShaderInstance _apply;

    public bool Enabled = true;

    public VgLightCapOverlay()
    {
        IoCManager.InjectDependencies(this);
        // Before anything else drawn under the world.
        ZIndex = -1000;
        _cap = _proto.Index(CapShader).InstanceUnique();
        _apply = _proto.Index(ApplyShader).Instance();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var viewport = args.Viewport;
        if (!Enabled || viewport.Eye is not { DrawLight: true } eye || !_light.Enabled)
            return;

        var light = viewport.LightRenderTarget;
        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.Scale?.Size != light.Size)
        {
            res.Scale?.Dispose();
            res.Scale = _clyde.CreateRenderTarget(light.Size, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "vg-light-cap");
        }

        // The light buffer covers what the viewport shows, at its own resolution.
        var lightScale = light.Size / (Vector2) viewport.Size;
        var matrix = light.GetWorldToLocalMatrix(eye, viewport.RenderScale * lightScale);
        var bounds = args.WorldBounds;
        var region = new UIBox2i(0, 0, light.Size.X, light.Size.Y);
        var handle = args.WorldHandle;
        var scale = res.Scale;

        // The buffer's texture runs from the bottom left of what the viewport shows to its top right (a render
        // target's first row is the bottom of the screen). Taken the other way up, the tile corners slide against
        // the floor whenever the view moves up or down.
        var bottomLeft = bounds.BottomLeft;
        var across = bounds.TopRight - bounds.TopLeft;
        var up = bounds.TopLeft - bottomLeft;
        var worldToTile = WorldToTile(args.MapId, eye.Position.Position, bounds);
        var uvToTile = new Matrix3x2(across.X, across.Y, up.X, up.Y, bottomLeft.X, bottomLeft.Y) * worldToTile;
        if (!Matrix3x2.Invert(uvToTile, out var tileToUv))
            return;

        _cap.SetParameter("uvToTile", uvToTile);
        _cap.SetParameter("tileToUv", tileToUv);
        _cap.SetParameter("selfTile", Vector2.Transform(eye.Position.Position, worldToTile));

        handle.RenderInRenderTarget(scale, () =>
        {
            handle.UseShader(_cap);
            handle.SetTransform(matrix);
            handle.DrawTextureRectRegion(light.Texture, bounds, subRegion: region);
        }, Color.White);

        handle.RenderInRenderTarget(light, () =>
        {
            handle.UseShader(_apply);
            handle.SetTransform(matrix);
            handle.DrawTextureRectRegion(scale.Texture, bounds, subRegion: region);
        }, null);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>
    ///     World coordinates to tile coordinates of the grid whose tiles light follows: the one the eye is over, or else
    ///     one in view. With no grid in view, the world's own axes.
    /// </summary>
    private Matrix3x2 WorldToTile(MapId map, Vector2 eye, Box2Rotated bounds)
    {
        var maps = _entities.System<SharedMapSystem>();
        var transform = _entities.System<SharedTransformSystem>();
        if (!maps.TryFindGridAt(map, eye, out var uid, out var grid))
        {
            _grids.Clear();
            if (maps.TryGetMap(map, out var mapUid))
                maps.FindGridsIntersecting(mapUid.Value, bounds.CalcBoundingBox(), ref _grids);
            if (_grids.Count == 0)
                return Matrix3x2.Identity;
            (uid, grid) = _grids[0];
        }

        return transform.GetInvWorldMatrix(uid) * Matrix3x2.CreateScale(1f / grid.TileSize);
    }

    private List<Entity<MapGridComponent>> _grids = new();

    protected override void DisposeBehavior()
    {
        _resources.Dispose();
        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTexture? Scale;

        public void Dispose()
        {
            Scale?.Dispose();
        }
    }
}
