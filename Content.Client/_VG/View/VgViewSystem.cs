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
///     see: every one is either seen or black, walls (opaque turfs) are seen and nothing behind them is, and it changes
///     when you step onto another tile, not as you slide. SS14 draws soft shadows cast from the eye's exact position,
///     which slide around with the camera instead.
/// </summary>
/// <remarks>
///     Only the drawing changes: the engine's field of view is turned off on the client's eye, while the mob's
///     <see cref="EyeComponent.DrawFov"/> stays on, so examining and other line-of-sight checks still stop at walls.
///     BYOND's own algorithm isn't published; this follows its behaviour (see <see cref="VgViewOverlay"/>).
/// </remarks>
public sealed class VgViewSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private bool _enabled;
    private bool _overriding;
    private VgViewOverlay _overlay = default!;

    /// <summary>
    ///     Whether BYOND's view is drawn for the local eye this frame.
    /// </summary>
    public bool Active { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new VgViewOverlay(EntityManager, this);
        _overlays.AddOverlay(_overlay);
        Subs.CVar(_cfg, VgCCVars.ByondView, value => _enabled = value, true);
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
    ///     The grid and tile the local view is worked out from: the tile the server has the mob on (what it stands
    ///     in, if it's in a locker). Off a grid there's nothing to see past.
    /// </summary>
    public bool TryGetOrigin(out Entity<MapGridComponent> grid, out Vector2i tile)
    {
        grid = default;
        tile = default;
        if (_player.LocalEntity is not { } local || !TryComp<EyeComponent>(local, out var eyeComp))
            return false;

        var viewer = eyeComp.Target ?? local;
        if (Transform(viewer).GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return false;

        grid = (gridUid, gridComp);
        tile = _map.TileIndicesFor(grid, _transform.GetMapCoordinates(viewer));
        return true;
    }

    /// <summary>
    ///     An opaque turf: something anchored on it blocks sight (walls, closed airlocks).
    /// </summary>
    public bool Opaque(Entity<MapGridComponent> grid, Vector2i tile, EntityQuery<OccluderComponent> occluders)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (occluders.TryComp(uid, out var occluder) && occluder.Enabled)
                return true;
        }

        return false;
    }
}
