namespace Content.Server._VG.Chemistry.Machines;

/// <summary>
///     vg13 <c>/obj/machinery/chemtemper</c>: the directed laser heater and the cryonic wave projector. Switched on and off
///     by hand, it pours <see cref="Energy"/> joules into the container on it every 2 s object tick while powered.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class VgChemTemperComponent : Component
{
    /// <summary>vg13 thermal_energy_transfer: 27000 J a tick for the heater (tier 1 laser), -27000 for the cooler.</summary>
    [DataField]
    public float Energy = 27000;

    /// <summary>vg13 max_temperature: none for the heater's laser, 0 K for the cooler (kept above TCMB).</summary>
    [DataField]
    public float? Limit;

    [DataField]
    public bool Working;

    /// <summary>vg13's object subsystem fires every 2 seconds.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    [DataField, AutoPausedField]
    public TimeSpan NextTick;
}
