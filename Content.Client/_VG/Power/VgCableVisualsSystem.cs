// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Power;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Power;

/// <summary>Draws a vg13 cable: the "d1-d2" state of its icon in the cable's colour.</summary>
public sealed class VgCableVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<VgCableComponent, ComponentStartup>((uid, comp, _) => Refresh(uid, comp));
        SubscribeLocalEvent<VgCableComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Refresh(uid, comp));
    }

    private void Refresh(EntityUid uid, VgCableComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        var (low, high) = comp.D1 <= comp.D2 ? (comp.D1, comp.D2) : (comp.D2, comp.D1);
        _sprite.LayerSetRsiState((uid, sprite), 0, $"{low}-{high}");
        _sprite.SetColor((uid, sprite), comp.Color);
    }
}
