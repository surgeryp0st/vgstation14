using Content.Server.Atmos.Piping.Unary.Components;

namespace Content.Server.Atmos.Piping.Unary.EntitySystems;

// VG: vg13 tank control consoles drive their tanks' injectors by radio.
public sealed partial class GasOutletInjectorSystem
{
    /// <summary>vg13 outlet_injector receive_signal(): power_toggle.</summary>
    public void VgToggle(EntityUid uid, GasOutletInjectorComponent injector)
    {
        injector.Enabled = !injector.Enabled;
        UpdateAppearance(uid, injector);
    }

    /// <summary>vg13 outlet_injector receive_signal(): set_volume_rate (L/s, not below 0).</summary>
    public void VgSetRate(GasOutletInjectorComponent injector, float rate)
    {
        injector.TransferRate = Math.Max(rate, 0f);
    }
}
