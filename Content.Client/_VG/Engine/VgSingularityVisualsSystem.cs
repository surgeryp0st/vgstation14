// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Engine;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._VG.Engine;

/// <summary>
///     Draws a singularity at its size: vg13 swaps its icon for a bigger sheet (96×96 up to 288×288) as it grows,
///     with the chain overlay on a chained one.
/// </summary>
public sealed class VgSingularityVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSingularityComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgSingularityComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnStartup(Entity<VgSingularityComponent> ent, ref ComponentStartup args) => Update(ent);

    private void OnState(Entity<VgSingularityComponent> ent, ref AfterAutoHandleStateEvent args) => Update(ent);

    private void Update(Entity<VgSingularityComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var size = ent.Comp.CurrentSize;
        var rsi = size == 1 ? "_VG/obj/singularity.rsi" : $"_VG/effects/{size * 32}x{size * 32}.rsi";
        var path = new ResPath(rsi);
        var spriteEnt = (ent.Owner, sprite);
        _sprite.LayerSetRsi(spriteEnt, VgSingularityLayers.Body, path, $"singularity_s{size}");

        var chained = ent.Comp.Chained && size <= 9;
        _sprite.LayerSetVisible(spriteEnt, VgSingularityLayers.Chain, chained);
        if (chained)
            _sprite.LayerSetRsi(spriteEnt, VgSingularityLayers.Chain, path, $"chain_s{size}");
    }
}
