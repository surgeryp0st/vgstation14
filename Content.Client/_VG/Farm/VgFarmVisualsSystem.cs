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
        if (AppearanceSystem.TryGetData<bool>(uid, VgChickenVisuals.Plucked, out var plucked, args.Component) && plucked)
            color = "plucked";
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
        SpriteSystem.LayerSetRsiState((uid, args.Sprite), 0, active ? component.ActiveState : component.IdleState);
    }
}

/// <summary>vg13 egg icon_state "egg-[colour]" once a crayon's coloured it.</summary>
public sealed class VgEggVisualsSystem : VisualizerSystem<VgEggComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgEggComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null || !AppearanceSystem.TryGetData<string>(uid, VgEggVisuals.Color, out var color, args.Component))
            return;
        SpriteSystem.LayerSetRsiState((uid, args.Sprite), 0, $"egg-{color}");
    }
}

/// <summary>vg13 box update_icon(): box_[size], box_[size]_dead.</summary>
public sealed class VgBoxVisualsSystem : VisualizerSystem<VgBoxComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgBoxComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;
        if (!AppearanceSystem.TryGetData<int>(uid, VgBoxVisuals.Size, out var size, args.Component))
            size = component.Size;
        AppearanceSystem.TryGetData<bool>(uid, VgBoxVisuals.Dead, out var dead, args.Component);
        SpriteSystem.LayerSetRsiState((uid, args.Sprite), 0, dead ? $"box_{size}_dead" : $"box_{size}");
    }
}

