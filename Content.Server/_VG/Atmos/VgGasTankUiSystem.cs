using Content.Server._VG.VGUI;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.VGUI;
using Content.Shared.Atmos.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13's tank window (tanks.tmpl) on SS14's gas tanks and jetpacks: the data from SS14's tank, and its clicks
///     turned into SS14's own tank messages.
/// </summary>
public sealed class VgGasTankUiSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private GasTankSystem _tanks = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GasTankComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<GasTankComponent, VgUiActionEvent>(OnVgUiAction);
    }

    /// <summary>The release pressure the tank came with (vg13's TANK_DEFAULT_RELEASE_PRESSURE, per SS14 tank).</summary>
    private float DefaultRelease(EntityUid uid, GasTankComponent tank)
    {
        return MetaData(uid).EntityPrototype is { } proto && proto.TryGetComponent<GasTankComponent>(out var initial, _factory)
            ? initial.ReleasePressure
            : tank.ReleasePressure;
    }

    private void OnVgUiData(Entity<GasTankComponent> ent, ref VgUiDataEvent args)
    {
        args.Data = new
        {
            TankPressure = MathF.Round(MathF.Max(0, ent.Comp.Air.Pressure)),
            ReleasePressure = MathF.Round(ent.Comp.ReleasePressure),
            DefaultReleasePressure = MathF.Round(DefaultRelease(ent, ent.Comp)),
            MaxReleasePressure = MathF.Round(ent.Comp.MaxReleasePressure),
            ValveOpen = ent.Comp.IsConnected,
            MaskConnected = _tanks.CanConnectToInternals(ent),
        };
    }

    /// <summary>vg13 Topic(): dist_p (a step, max or reset) and stat (the valve).</summary>
    private void OnVgUiAction(Entity<GasTankComponent> ent, ref VgUiActionEvent args)
    {
        BoundUserInterfaceMessage? message = null;
        switch (args.Action)
        {
            case "dist_p" when args.TryGetString("value", out var value):
                var pressure = value switch
                {
                    "max" => ent.Comp.MaxReleasePressure,
                    "reset" => DefaultRelease(ent, ent.Comp),
                    _ when float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var step)
                        && float.IsFinite(step) => ent.Comp.ReleasePressure + step,
                    _ => ent.Comp.ReleasePressure,
                };
                message = new GasTankSetPressureMessage { Pressure = pressure };
                break;
            case "stat":
                message = new GasTankToggleInternalsMessage();
                break;
        }
        if (message == null)
            return;
        message.Actor = args.Actor;
        RaiseLocalEvent(ent, (object) message);
    }
}
