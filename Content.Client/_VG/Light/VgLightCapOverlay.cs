// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Client.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Light;

/// <summary>
///     vg13's cap on light (lighting_corner.dm): however many lights reach a spot, it is never brighter than fully lit,
///     so a lit room shows its sprites as they are drawn instead of dim near the edges of each light and washed out
///     where several meet. SS14's engine adds lights up with no limit. This runs after the engine has finished the
///     viewport's light buffer and before it draws the world with it: one pass works out, for every pixel of the
///     buffer, the scale that brings its brightest channel back to full (keeping the colour), and a second multiplies
///     the buffer by it.
/// </summary>
public sealed class VgLightCapOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> CapShader = "VgLightCap";
    private static readonly ProtoId<ShaderPrototype> ApplyShader = "VgLightCapApply";

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    [Dependency] private IClyde _clyde = default!;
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
        _cap = _proto.Index(CapShader).Instance();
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
