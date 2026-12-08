// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Power;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Power;

/// <summary>Draws a vg13 cable coil in its colour.</summary>
public sealed class VgCableCoilVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<VgCableCoilComponent, ComponentStartup>((uid, comp, _) => Refresh(uid, comp));
        SubscribeLocalEvent<VgCableCoilComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Refresh(uid, comp));
    }

    private void Refresh(EntityUid uid, VgCableCoilComponent comp)
    {
        if (comp.Tint && TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.SetColor((uid, sprite), comp.Color);
    }
}
