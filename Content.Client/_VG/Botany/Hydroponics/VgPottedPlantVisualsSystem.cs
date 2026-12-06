using Content.Shared._VG.Botany.Hydroponics;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._VG.Botany.Hydroponics;

/// <summary>vg13 pottedplant/claypot update_icon(): the pot ("claypot" or "claypot-large") and the plant as it was.</summary>
public sealed class VgPottedPlantVisualsSystem : EntitySystem
{
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPottedPlantComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgPottedPlantComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgPottedPlantComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        Entity<SpriteComponent?> ent = (uid, sprite);

        _sprite.LayerSetRsiState(ent, 0, comp.Large ? "claypot-large" : "claypot");

        if (!_sprite.LayerMapTryGet(ent, VgPottedPlantLayers.Plant, out var layer, false))
            return;

        if (comp.PlantRsi == null || comp.PlantState == null)
        {
            _sprite.LayerSetVisible(ent, layer, false);
            return;
        }

        var path = new ResPath(comp.PlantRsi);
        if (!path.IsRooted)
            path = new ResPath("/Textures") / path;
        if (!_resources.TryGetResource<RSIResource>(path, out var rsi))
        {
            _sprite.LayerSetVisible(ent, layer, false);
            return;
        }

        var state = comp.PlantState;
        if (!rsi.RSI.TryGetState(state, out _))
            state = state.StartsWith("harvest") ? "harvest" : state;
        if (!rsi.RSI.TryGetState(state, out _))
        {
            _sprite.LayerSetVisible(ent, layer, false);
            return;
        }

        _sprite.LayerSetRsi(ent, layer, rsi.RSI, state);
        _sprite.LayerSetVisible(ent, layer, true);
    }
}
