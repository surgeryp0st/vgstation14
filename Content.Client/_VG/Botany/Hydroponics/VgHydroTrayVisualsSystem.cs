using Content.Shared._VG.Botany.Hydroponics;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._VG.Botany.Hydroponics;

/// <summary>
///     Draws a vg13 hydroponics tray from what the server sends (vg13 update_icon()): the water and toxin in it, the
///     plant, the lid and the alert lights.
/// </summary>
public sealed class VgHydroTrayVisualsSystem : EntitySystem
{
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgHydroTrayComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgHydroTrayComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgHydroTrayComponent tray)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var ent = (uid, sprite);
        var v = tray.Visuals;

        Set(ent, VgHydroTrayLayers.Lights, !tray.IsSoil, v.Powered && tray.LightOn ? "lightson" : "lightsoff");
        if (_sprite.LayerMapTryGet(ent, VgHydroTrayLayers.Toxin, out var toxin, false))
            _sprite.LayerSetColor(ent, toxin, Color.White.WithAlpha(v.ToxinAlpha / 255f));
        Set(ent, VgHydroTrayLayers.Water, !tray.IsSoil, $"waterlevel_{v.Water}");

        SetPlant(ent, VgHydroTrayLayers.Roots, v.PlantRsi, v.RootsState);
        SetPlant(ent, VgHydroTrayLayers.Plant, v.PlantRsi, v.PlantState);

        Set(ent, VgHydroTrayLayers.LidBack, tray.LidClosed, null);
        Set(ent, VgHydroTrayLayers.LidFront, tray.LidClosed, null);
        Set(ent, VgHydroTrayLayers.LowHealth, (v.Alerts & VgTrayAlerts.LowHealth) != 0, null);
        Set(ent, VgHydroTrayLayers.LowNutrient, (v.Alerts & VgTrayAlerts.LowNutrient) != 0, null);
        Set(ent, VgHydroTrayLayers.Alert, (v.Alerts & VgTrayAlerts.Alert) != 0, null);
        Set(ent, VgHydroTrayLayers.LowWater, (v.Alerts & VgTrayAlerts.LowWater) != 0, null);
        Set(ent, VgHydroTrayLayers.Harvest, (v.Alerts & VgTrayAlerts.Harvest) != 0, null);
    }

    private void Set(Entity<SpriteComponent> ent, VgHydroTrayLayers key, bool visible, string? state)
    {
        if (!_sprite.LayerMapTryGet(ent.AsNullable(), key, out var layer, false))
            return;
        _sprite.LayerSetVisible(ent.AsNullable(), layer, visible);
        if (visible && state != null)
            _sprite.LayerSetRsiState(ent.AsNullable(), layer, state);
    }

    private void SetPlant(Entity<SpriteComponent> ent, VgHydroTrayLayers key, string? rsiPath, string? state)
    {
        if (!_sprite.LayerMapTryGet(ent.AsNullable(), key, out var layer, false))
            return;

        if (rsiPath == null || state == null)
        {
            _sprite.LayerSetVisible(ent.AsNullable(), layer, false);
            return;
        }

        var path = new ResPath(rsiPath);
        if (!path.IsRooted)
            path = new ResPath("/Textures") / path;
        if (!_resources.TryGetResource<RSIResource>(path, out var rsi))
        {
            _sprite.LayerSetVisible(ent.AsNullable(), layer, false);
            return;
        }

        // A plant without its "-constrained" (lid) or later harvest states draws the plain one.
        if (!rsi.RSI.TryGetState(state, out _))
        {
            var plain = state.Replace("-constrained", string.Empty);
            if (!rsi.RSI.TryGetState(plain, out _))
                plain = plain.StartsWith("harvest") ? "harvest" : plain;
            if (!rsi.RSI.TryGetState(plain, out _))
            {
                _sprite.LayerSetVisible(ent.AsNullable(), layer, false);
                return;
            }

            state = plain;
        }

        _sprite.LayerSetRsi(ent.AsNullable(), layer, rsi.RSI, state);
        _sprite.LayerSetVisible(ent.AsNullable(), layer, true);
    }
}
