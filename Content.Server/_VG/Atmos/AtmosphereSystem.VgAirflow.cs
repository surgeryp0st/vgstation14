using Content.Shared._VG.CCVar;
using Content.Shared.Atmos;

namespace Content.Server.Atmos.EntitySystems;

/// <summary>
///     vg13 ZAS airflow threshold for SS14's Monstermos: when the tiles an equalization joins differ by less than
///     airflow_lightest_pressure (percent of an atmosphere), the air equalizes without space wind. Otherwise a door
///     between two big rooms a few kPa apart funnels their whole imbalance through one tile and whooshes.
/// </summary>
public sealed partial class AtmosphereSystem
{
    /// <summary>Set for the equalization in progress whose pressure spread is under vg13's threshold.</summary>
    private bool _vgQuietAirflow;

    private static void VgTrackPressure(GasMixture air, ref float min, ref float max)
    {
        var pressure = air.Pressure;
        if (pressure < min)
            min = pressure;
        if (pressure > max)
            max = pressure;
    }

    private bool VgQuietAirflow(float min, float max)
    {
        var threshold = _cfg.GetCVar(VgCCVars.AirflowLightestPressure) / 100f * Atmospherics.OneAtmosphere;
        return max - min < threshold;
    }
}
