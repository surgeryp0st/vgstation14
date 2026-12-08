// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Power;
using Content.Shared.Hands;
using Content.Shared.Item;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Power;

/// <summary>Draws a vg13 cable coil in its colour, on the floor and in the hand.</summary>
public sealed class VgCableCoilVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedItemSystem _item = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<VgCableCoilComponent, ComponentStartup>((uid, comp, _) => Refresh(uid, comp));
        SubscribeLocalEvent<VgCableCoilComponent, AfterAutoHandleStateEvent>((uid, comp, _) =>
        {
            Refresh(uid, comp);
            _item.VisualsChanged(uid);
        });
        SubscribeLocalEvent<VgCableCoilComponent, HeldVisualsUpdatedEvent>(OnHeld);
    }

    private void OnHeld(Entity<VgCableCoilComponent> coil, ref HeldVisualsUpdatedEvent args) // class event
    {
        if (!coil.Comp.Tint || !TryComp<SpriteComponent>(args.User, out var sprite))
            return;
        foreach (var key in args.RevealedLayers)
        {
            if (_sprite.LayerMapTryGet((args.User, sprite), key, out var layer, false))
                _sprite.LayerSetColor((args.User, sprite), layer, coil.Comp.Color);
        }
    }

    private void Refresh(EntityUid uid, VgCableCoilComponent comp)
    {
        if (comp.Tint && TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.SetColor((uid, sprite), comp.Color);
    }
}
