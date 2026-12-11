// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Wires;
using Content.Shared._VG.Atmos;
using Content.Shared.Wires;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13's air alarm wires (code/datums/wires/alarm.dm) other than power and AI control, which are SS14's: ID scan
///     (cut locks it, pulse toggles the lock), syphon (cut panics, pulse swaps filtering and panic) and alarm (cut, the
///     alarm reads a danger whatever the air).
/// </summary>
[DataDefinition]
public sealed partial class VgAirAlarmWireAction : ComponentWireAction<VgAirAlarmComponent>
{
    [DataField(required: true)]
    public VgAirAlarmWire Kind;

    public override Color Color { get; set; } = Color.Orange;
    public override string Name { get; set; } = "wire-name-vg-air-alarm";
    public override object StatusKey => Kind;

    private VgAirAlarmSystem Alarms => EntityManager.System<VgAirAlarmSystem>();

    public override StatusLightState? GetLightState(Wire wire, VgAirAlarmComponent comp) => Kind switch
    {
        VgAirAlarmWire.IdScan => comp.Locked ? StatusLightState.On : StatusLightState.Off,
        VgAirAlarmWire.Syphon => comp.Mode == VgAirAlarmSystem.ModePanic ? StatusLightState.BlinkingFast : StatusLightState.On,
        _ => comp.DangerLevel > 0 ? StatusLightState.BlinkingSlow : StatusLightState.On,
    };

    public override bool Cut(EntityUid user, Wire wire, VgAirAlarmComponent comp)
    {
        var ent = (wire.Owner, comp);
        switch (Kind)
        {
            case VgAirAlarmWire.IdScan:
                Alarms.SetLocked(ent, true);
                break;
            case VgAirAlarmWire.Syphon:
                Alarms.SetMode(ent, VgAirAlarmSystem.ModePanic);
                break;
            case VgAirAlarmWire.Alarm:
                Alarms.SetAlarmWireCut(ent, true);
                break;
        }
        return true;
    }

    public override bool Mend(EntityUid user, Wire wire, VgAirAlarmComponent comp)
    {
        if (Kind == VgAirAlarmWire.Alarm)
            Alarms.SetAlarmWireCut((wire.Owner, comp), false);
        return true;
    }

    public override void Pulse(EntityUid user, Wire wire, VgAirAlarmComponent comp)
    {
        var ent = (wire.Owner, comp);
        switch (Kind)
        {
            case VgAirAlarmWire.IdScan:
                Alarms.SetLocked(ent, !comp.Locked);
                break;
            case VgAirAlarmWire.Syphon:
                Alarms.SetMode(ent, comp.Mode == VgAirAlarmSystem.ModeScrubbing ? VgAirAlarmSystem.ModePanic : VgAirAlarmSystem.ModeScrubbing);
                break;
        }
    }
}
