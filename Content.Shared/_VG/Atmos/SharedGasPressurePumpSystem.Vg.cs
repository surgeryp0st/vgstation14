using Content.Shared.Atmos.Components;

namespace Content.Shared.Atmos.EntitySystems;

// VG: vg13 atmospherics automation consoles drive pumps by radio.
public abstract partial class SharedGasPressurePumpSystem
{
    /// <summary>vg13 binary/pump receive_signal(): power and set_target_pressure; null leaves a setting alone.</summary>
    public void VgCommand(Entity<GasPressurePumpComponent> ent, bool? power, float? pressure = null)
    {
        if (power is { } on)
            ent.Comp.Enabled = on;
        if (pressure is { } p)
            ent.Comp.TargetPressure = Math.Clamp(p, 0f, ent.Comp.MaxTargetPressure);
        Dirty(ent);
        UpdateAppearance((ent.Owner, ent.Comp, null));
    }
}
