using Content.Shared._VG.Guns;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Guns;

/// <summary>
///     Draws a vg13 gun's icon state (<see cref="VgFirearmComponent"/>): the one the server worked out for a ballistic
///     gun, or for an energy gun vg13's charge state (energy.dm update_icon()), from the shots left and the mode.
/// </summary>
public sealed class VgFirearmVisualizerSystem : VisualizerSystem<VgFirearmComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgFirearmComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        // vg13's energy shotgun: the pumped overlay.
        if (component.PumpedOverlay is { } overlay && args.Sprite.BaseRSI is { } baseRsi && baseRsi.TryGetState(overlay, out _))
        {
            if (!SpriteSystem.LayerMapTryGet((uid, args.Sprite), VgFirearmVisuals.Pumped, out var layer, false))
            {
                layer = SpriteSystem.AddRsiLayer((uid, args.Sprite), overlay);
                SpriteSystem.LayerMapSet((uid, args.Sprite), VgFirearmVisuals.Pumped, layer);
            }

            AppearanceSystem.TryGetData<bool>(uid, VgFirearmVisuals.Pumped, out var pumped, args.Component);
            SpriteSystem.LayerSetVisible((uid, args.Sprite), layer, pumped);
        }

        string? state;
        if (component.ChargeStep > 0)
        {
            if (component.State is not { } prefix)
                return;

            if (AppearanceSystem.TryGetData<string>(uid, BatteryWeaponFireModeVisuals.State, out var mode, args.Component) &&
                component.Modes.TryGetValue(mode, out var fireMode) && fireMode.State != null)
            {
                prefix = fireMode.State;
            }

            AppearanceSystem.TryGetData<int>(uid, AmmoVisuals.AmmoCount, out var shots, args.Component);
            // vg13: with no power cell, the gun looks as if it had an empty one.
            AppearanceSystem.TryGetData<int>(uid, AmmoVisuals.AmmoMax, out var capacity, args.Component);
            var ratio = capacity > 0 ? Math.Clamp(100f * shots / capacity, 0, 100) : 0;
            if (component.ChargeQuarters)
            {
                state = prefix + (capacity <= 0 ? 0 : shots >= capacity ? 5 : shots <= 0 ? 0 : (int) MathF.Ceiling(ratio / 25));
            }
            else
            {
                // Half and over rounds down, under half rounds up: only an empty gun shows empty.
                var step = component.ChargeStep;
                ratio = ratio >= 50 ? MathF.Floor(ratio / step) * step : MathF.Ceiling(ratio / step) * step;
                state = prefix + (int) ratio;
            }
        }
        else if (!AppearanceSystem.TryGetData(uid, VgFirearmVisuals.State, out state, args.Component))
        {
            return;
        }

        if (state != null && sprite.BaseRSI is { } rsi && rsi.TryGetState(state, out _))
            SpriteSystem.LayerSetRsiState((uid, sprite), 0, state);
    }
}
