using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Kitchen;

/// <summary>
///     vg13's pie on the face (messiness.dmi "pied", then "pied-2") and, for the one hit, the cream over the view
///     (<see cref="VgPiedOverlay"/>).
/// </summary>
public sealed partial class VgPiedVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string LayerKey = "vgPied";
    private static readonly ResPath Rsi = new("/Textures/_VG/mob/messiness.rsi");

    private readonly HashSet<EntityUid> _shown = new();
    private readonly List<EntityUid> _gone = new();
    private VgPiedOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new VgPiedOverlay();
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgPiedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var pied, out var sprite))
        {
            var state = pied.Prefix + (now >= pied.Start + VgPiedComponent.FirstStage ? "pied-2" : "pied");
            if (!_sprite.LayerMapTryGet((uid, sprite), LayerKey, out var layer, false))
            {
                layer = _sprite.AddLayer((uid, sprite), new SpriteSpecifier.Rsi(Rsi, state));
                _sprite.LayerMapSet((uid, sprite), LayerKey, layer);
                _shown.Add(uid);
                continue;
            }

            _sprite.LayerSetRsiState((uid, sprite), layer, state);
        }

        _gone.Clear();
        foreach (var uid in _shown)
        {
            if (!HasComp<VgPiedComponent>(uid))
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            _shown.Remove(uid);
            if (TryComp<SpriteComponent>(uid, out var sprite) && _sprite.LayerMapTryGet((uid, sprite), LayerKey, out var layer, false))
                _sprite.RemoveLayer((uid, sprite), layer);
        }
    }
}
