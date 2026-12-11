using Content.Server.Administration.Logs;
using Content.Server.Power.Components;
using Content.Shared._VG.VGUI;
using Content.Shared.Database;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;

namespace Content.Server._VG.Power;

/// <summary>
///     vg13's SMES window (smes.tmpl) on SS14's SMES: vg13's charge mode and input level are SS14's input breaker and
///     charge rate, its output switch and level SS14's output breaker and supply, kept to the SMES's own limits.
/// </summary>
public sealed class VgSmesUiSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedBatterySystem _battery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BatteryInterfaceComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<BatteryInterfaceComponent, VgUiActionEvent>(OnVgUiAction);
    }

    private static bool Connected<T>(EntityUid uid, IEntityManager entMan) where T : BasePowerNetComponent
    {
        return entMan.TryGetComponent(uid, out T? comp) && comp.Net != null;
    }

    private void OnVgUiData(Entity<BatteryInterfaceComponent> ent, ref VgUiDataEvent args)
    {
        if (!TryComp<BatteryComponent>(ent, out var battery) || !TryComp<PowerNetworkBatteryComponent>(ent, out var net))
            return;

        var charge = _battery.GetCharge((ent, battery));
        // vg13 chargemode: 0 off, 1 the exact level set, 2 as much as it can take.
        var mode = !net.CanCharge ? 0 : net.MaxChargeRate >= ent.Comp.MaxChargeRate ? 2 : 1;
        args.Data = new
        {
            StoredCapacity = battery.MaxCharge > 0 ? MathF.Round(1000 * charge / battery.MaxCharge) / 10 : 0,
            Charge = MathF.Round(charge / 1000),
            Capacity = MathF.Round(battery.MaxCharge / 1000),
            Charging = net.CurrentReceiving > 0,
            ChargeMode = mode,
            ChargeLoad = MathF.Round(net.CurrentReceiving),
            ChargeLevel = MathF.Round(net.MaxChargeRate),
            ChargeMax = MathF.Round(ent.Comp.MaxChargeRate),
            OutputOnline = net.CanDischarge,
            OutputLevel = MathF.Round(net.MaxSupply),
            OutputMax = MathF.Round(ent.Comp.MaxSupply),
            OutputLoad = MathF.Round(net.CurrentSupply),
            HasInput = Connected<BatteryChargerComponent>(ent, EntityManager),
            HasOutput = Connected<BatteryDischargerComponent>(ent, EntityManager),
        };
    }

    /// <summary>vg13 Topic(): cmode (auto, manual or off), input and output (min, max, or a typed level), online.</summary>
    private void OnVgUiAction(Entity<BatteryInterfaceComponent> ent, ref VgUiActionEvent args)
    {
        if (!TryComp<PowerNetworkBatteryComponent>(ent, out var net))
            return;

        args.TryGetString("value", out var value);
        switch (args.Action)
        {
            case "cmode":
                net.CanCharge = value != "off";
                if (value == "auto")
                    net.MaxChargeRate = ent.Comp.MaxChargeRate;
                _adminLog.Add(LogType.Action, $"{ToPrettyString(args.Actor):actor} set input breaker to {net.CanCharge} on {ToPrettyString(ent):target}");
                break;
            case "input":
                net.MaxChargeRate = Level(value, args, net.MaxChargeRate, ent.Comp.MinChargeRate, ent.Comp.MaxChargeRate);
                break;
            case "output":
                net.MaxSupply = Level(value, args, net.MaxSupply, ent.Comp.MinSupply, ent.Comp.MaxSupply);
                break;
            case "online":
                net.CanDischarge = !net.CanDischarge;
                _adminLog.Add(LogType.Action, $"{ToPrettyString(args.Actor):actor} set output breaker to {net.CanDischarge} on {ToPrettyString(ent):target}");
                break;
        }
    }

    private static float Level(string? value, VgUiActionEvent args, float current, float min, float max)
    {
        var level = value switch
        {
            "min" => min,
            "max" => max,
            "set" when args.TryGetFloat("level", out var typed) => typed,
            _ => current,
        };
        return Math.Clamp(level, min, max);
    }
}
