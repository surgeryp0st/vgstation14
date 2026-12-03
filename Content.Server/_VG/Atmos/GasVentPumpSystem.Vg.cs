using Content.Server.Atmos.Piping.Unary.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;

namespace Content.Server.Atmos.Piping.Unary.EntitySystems;

// VG: vg13 airlock programs drive their (dual-port) vents by radio.
public sealed partial class GasVentPumpSystem
{
    /// <summary>
    ///     vg13 dp_vent_pump receive_signal(): power, direction (release or siphon) and the external pressure bound
    ///     (0 to 50 atmospheres); null leaves a setting alone.
    /// </summary>
    public void VgCommand(EntityUid uid, GasVentPumpComponent vent, bool? power, bool? release = null, float? externalPressure = null)
    {
        if (power is { } on)
            vent.Enabled = on;
        if (release is { } r)
            vent.PumpDirection = r ? VentPumpDirection.Releasing : VentPumpDirection.Siphoning;
        if (externalPressure is { } p)
        {
            vent.PressureChecks = VentPressureBound.ExternalBound;
            vent.ExternalPressureBound = Math.Clamp(p, 0f, Atmospherics.OneAtmosphere * 50f);
        }
        UpdateState(uid, vent);
    }
}
