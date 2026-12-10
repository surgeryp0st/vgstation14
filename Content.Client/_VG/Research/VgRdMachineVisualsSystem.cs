using Content.Shared._VG.Research;
using Content.Shared.Wires;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Research;

/// <summary>Draws an R&amp;D machine's vg13 icon_state from what the server set (<see cref="VgRdMachineComponent"/>).</summary>
public sealed class VgRdMachineVisualsSystem : VisualizerSystem<VgRdMachineComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgRdMachineComponent comp, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        AppearanceSystem.TryGetData<string>(uid, VgRdMachineVisuals.State, out var suffix, args.Component);
        var open = AppearanceSystem.TryGetData<bool>(uid, WiresVisuals.MaintenancePanelState, out var panel, args.Component) && panel;
        var state = comp.BaseState + (open ? "_t" : suffix ?? string.Empty);
        if (SpriteSystem.LayerMapTryGet((uid, sprite), VgRdMachineLayers.Base, out var baseLayer, false))
            SpriteSystem.LayerSetRsiState((uid, sprite), baseLayer, state);

        var linked = AppearanceSystem.TryGetData<bool>(uid, VgRdMachineVisuals.Linked, out var link, args.Component) && link;
        if (SpriteSystem.LayerMapTryGet((uid, sprite), VgRdMachineLayers.Link, out var linkLayer, false))
            SpriteSystem.LayerSetVisible((uid, sprite), linkLayer, linked && !open);

        AppearanceSystem.TryGetData<string>(uid, VgRdMachineVisuals.Overlay, out var overlay, args.Component);
        if (SpriteSystem.LayerMapTryGet((uid, sprite), VgRdMachineLayers.Overlay, out var overlayLayer, false))
        {
            var show = !string.IsNullOrEmpty(overlay) && sprite.BaseRSI?.TryGetState(overlay, out _) == true;
            SpriteSystem.LayerSetVisible((uid, sprite), overlayLayer, show);
            if (show)
                SpriteSystem.LayerSetRsiState((uid, sprite), overlayLayer, overlay!);
        }
    }
}
