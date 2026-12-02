using Content.Shared._VG.Combat;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Combat;

/// <summary>
///     vg13's Targeted overlay on someone held up in gun mode: "locking" for the first two seconds, "locked" after.
/// </summary>
public sealed partial class VgHeldUpVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string LayerKey = "vgHeldUp";
    private static readonly ResPath Rsi = new("/Textures/_VG/effects/targeted.rsi");

    // Who has the overlay, to take it off once they're let go (VgAimSystem has the shutdown event).
    private readonly HashSet<EntityUid> _shown = new();
    private readonly List<EntityUid> _gone = new();

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgHeldUpComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var heldUp, out var sprite))
        {
            var state = now >= heldUp.LockedAt ? "locked" : "locking";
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
            if (!HasComp<VgHeldUpComponent>(uid))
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
