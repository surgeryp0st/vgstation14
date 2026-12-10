using Content.Shared.Atmos.Piping.Binary.Components;

namespace Content.Shared.Atmos.Piping.Binary.Systems;

// VG: vg13 atmospherics automation consoles drive volume pumps by radio.
public abstract partial class SharedGasVolumePumpSystem
{
    /// <summary>vg13 binary/volume_pump receive_signal(): power and set_transfer_rate; null leaves a setting alone.</summary>
    public void VgCommand(Entity<GasVolumePumpComponent> ent, bool? power, float? rate = null)
    {
        if (power is { } on)
            ent.Comp.Enabled = on;
        if (rate is { } r)
            ent.Comp.TransferRate = Math.Clamp(r, 0f, ent.Comp.MaxTransferRate);
        Dirty(ent);
        UpdateAppearance(ent.Owner, ent.Comp);
    }
}
