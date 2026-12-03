using Content.Shared._VG.Buckle;
using Content.Shared.Buckle.Components;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Buckle;

/// <summary>
///     Draws a chair's vg13 buckle overlay as the top layers of the mobs buckled into it, so it covers them as vg13's
///     ABOVE_HUMAN_PLANE overlay does. The mob faces the way the chair does, so the layer's direction matches the chair's.
/// </summary>
public sealed partial class VgBuckleOverlaySystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string LayerKey = "vgBuckleOverlay";

    private readonly List<EntityUid> _gone = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBuckleOverlayComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<VgBuckleOverlayComponent> ent, ref ComponentShutdown args)
    {
        foreach (var mob in ent.Comp.Drawn)
            Remove(mob, ent.Comp);
        ent.Comp.Drawn.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<VgBuckleOverlayComponent, StrapComponent, SpriteComponent>();
        while (query.MoveNext(out _, out var overlay, out var strap, out var chairSprite))
        {
            var buckled = strap.BuckledEntities;
            if (overlay.Drawn.Count == 0 && buckled.Count == 0)
                continue;

            _gone.Clear();
            foreach (var mob in overlay.Drawn)
            {
                if (!buckled.Contains(mob))
                    _gone.Add(mob);
            }

            foreach (var mob in _gone)
            {
                Remove(mob, overlay);
                overlay.Drawn.Remove(mob);
            }

            foreach (var mob in buckled)
            {
                if (overlay.Drawn.Contains(mob) || !TryComp<SpriteComponent>(mob, out var mobSprite) ||
                    chairSprite.BaseRSI is not { } rsi)
                    continue;

                for (var i = 0; i < overlay.States.Count; i++)
                {
                    var layer = _sprite.AddRsiLayer((mob, mobSprite), overlay.States[i], rsi);
                    _sprite.LayerMapSet((mob, mobSprite), LayerKey + i, layer);
                }

                overlay.Drawn.Add(mob);
            }
        }
    }

    private void Remove(EntityUid mob, VgBuckleOverlayComponent overlay)
    {
        if (TerminatingOrDeleted(mob) || !TryComp<SpriteComponent>(mob, out var mobSprite))
            return;

        for (var i = 0; i < overlay.States.Count; i++)
            _sprite.RemoveLayer((mob, mobSprite), LayerKey + i, false);
    }
}
