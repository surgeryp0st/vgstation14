using Content.Server.Atmos.Piping.Unary.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;

namespace Content.Server.Atmos.Piping.Unary.EntitySystems;

// VG: vg13 atmospherics automation consoles drive scrubbers by radio.
public sealed partial class GasVentScrubberSystem
{
    /// <summary>
    ///     vg13 vent_scrubber receive_signal(): power, scrubbing (or siphoning) and which gases it scrubs; null leaves
    ///     a setting alone.
    /// </summary>
    public void VgCommand(EntityUid uid, GasVentScrubberComponent scrubber, bool? power, bool? scrubbing = null,
        IReadOnlyDictionary<Gas, bool>? gases = null)
    {
        if (power is { } on)
            scrubber.Enabled = on;
        if (scrubbing is { } s)
            scrubber.PumpDirection = s ? ScrubberPumpDirection.Scrubbing : ScrubberPumpDirection.Siphoning;
        if (gases != null)
        {
            foreach (var (gas, scrub) in gases)
            {
                if (scrub)
                    scrubber.FilterGases.Add(gas);
                else
                    scrubber.FilterGases.Remove(gas);
            }
        }
        UpdateState(uid, scrubber);
    }
}
