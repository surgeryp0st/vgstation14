using Content.Shared._VG.Farm;
using Content.Shared.Mobs;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Farm;

/// <summary>vg13 chicken icon_state "chicken_[body_color]" and "chicken_[body_color]_dead".</summary>
public sealed class VgChickenVisualsSystem : VisualizerSystem<VgChickenComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgChickenComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;
        if (!AppearanceSystem.TryGetData<string>(uid, VgChickenVisuals.Color, out var color, args.Component))
            color = component.Color ?? "brown";

        var dead = AppearanceSystem.TryGetData<MobState>(uid, MobStateVisuals.State, out var state, args.Component) &&
                   state != MobState.Alive;
        SpriteSystem.LayerSetRsiState((uid, args.Sprite), 0, dead ? $"chicken_{color}_dead" : $"chicken_{color}");
    }
}

/// <summary>vg13 egg_incubator update_icon(): incubator_old_on while it has eggs and power.</summary>
public sealed class VgEggIncubatorVisualsSystem : VisualizerSystem<VgEggIncubatorComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgEggIncubatorComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;
        AppearanceSystem.TryGetData<bool>(uid, VgEggIncubatorVisuals.Active, out var active, args.Component);
        SpriteSystem.LayerSetRsiState((uid, args.Sprite), 0, active ? "incubator_old_on" : "incubator_old");
    }
}
