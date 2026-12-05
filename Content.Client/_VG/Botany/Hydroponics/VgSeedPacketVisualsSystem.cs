using Content.Shared._VG.Botany.Hydroponics;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._VG.Botany.Hydroponics;

/// <summary>
///     vg13 seed packets are drawn from their plant's icon file ("seed" state), so a packet of a mutant line shows its
///     plant.
/// </summary>
public sealed class VgSeedPacketVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSeedPacketComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgSeedPacketComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgSeedPacketComponent comp)
    {
        if (comp.Rsi is not { } rsi || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var path = new ResPath(rsi);
        if (path.TryRelativeTo(new ResPath("/Textures"), out var rel))
            path = rel.Value;
        _sprite.LayerSetRsi((uid, sprite), 0, path, comp.State);
    }
}
