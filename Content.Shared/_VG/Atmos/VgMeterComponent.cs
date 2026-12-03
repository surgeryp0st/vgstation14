using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13 /obj/machinery/meter (atmoalter/meter.dm): sits on a pipe and shows its pressure on a dial, read out in
///     full (pressure, temperature) when clicked or examined. Server-side, as pipes are.
/// </summary>
[RegisterComponent]
public sealed partial class VgMeterComponent : Component
{
    [ViewVariables]
    public EntityUid? Pipe;

    [ViewVariables]
    public TimeSpan NextTick;
}

[Serializable, NetSerializable]
public enum VgMeterVisuals : byte
{
    /// <summary>The icon state, a string: meterX, meter0, meter1_1 .. meter3_6, meter4.</summary>
    State,
}
