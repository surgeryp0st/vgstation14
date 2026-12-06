using Content.Server.Atmos.Piping.Unary.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;

namespace Content.Server.Atmos.Piping.Unary.EntitySystems;

// VG: vg13 airlock programs drive their (dual-port) vents by radio.
public sealed partial class GasVentPumpSystem
{
    /// <summary>
    ///     vg13 vent_pump / dp_vent_pump receive_signal(): power, direction (release or siphon), which bounds it
    ///     checks, and the external and internal pressure bounds (0 to 50 atmospheres); null leaves a setting alone.
    /// </summary>
    public void VgCommand(EntityUid uid, GasVentPumpComponent vent, bool? power, bool? release = null,
        float? externalPressure = null, VentPressureBound? checks = null, float? internalPressure = null)
    {
        if (power is { } on)
            vent.Enabled = on;
        if (release is { } r)
            vent.PumpDirection = r ? VentPumpDirection.Releasing : VentPumpDirection.Siphoning;
        if (checks is { } c)
            vent.PressureChecks = c;
        if (externalPressure is { } p)
            vent.ExternalPressureBound = Math.Clamp(p, 0f, Atmospherics.OneAtmosphere * 50f);
        if (internalPressure is { } i)
            vent.InternalPressureBound = Math.Clamp(i, 0f, Atmospherics.OneAtmosphere * 50f);
        UpdateState(uid, vent);
    }
}
