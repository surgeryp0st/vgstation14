using Content.Shared.Atmos;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13 /obj/machinery/portable_atmospherics/pump (pump.dm): a 2000 L tank on wheels that, while on, siphons the
///     air around it (or from a holding tank) up to a target pressure, or releases its own into it at up to 300 L a
///     machinery tick. Needs no power. On a connector port it shares its air with the pipe network.
/// </summary>
[RegisterComponent]
public sealed partial class VgPortablePumpComponent : Component
{
    [DataField]
    public GasMixture Air = new(2000f) { Temperature = Atmospherics.T20C };

    [DataField]
    public bool On;

    /// <summary>vg13 direction_out: releasing rather than siphoning.</summary>
    [DataField]
    public bool Out;

    [DataField]
    public float TargetPressure = 100f;

    [DataField]
    public float MaxPressure = 10 * Atmospherics.OneAtmosphere;

    /// <summary>Litres a machinery tick, at the pump's own pressure, when releasing.</summary>
    [DataField]
    public float Throughput = 300f;

    [DataField]
    public ItemSlot TankSlot = new();

    [DataField]
    public string PortName = "port";

    /// <summary>Time since the last vg13 machinery tick (2 s).</summary>
    public float Accumulator;
}

[Serializable, NetSerializable]
public enum VgPortablePumpUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum VgPortablePumpVisuals : byte
{
    On,
    Tank,
    Port,
}

[Serializable, NetSerializable]
public sealed class VgPortablePumpState(
    bool on,
    bool @out,
    float target,
    float max,
    float pressure,
    bool port,
    string? tankName,
    float tankPressure) : BoundUserInterfaceState
{
    public readonly bool On = on;
    public readonly bool Out = @out;
    public readonly float Target = target;
    public readonly float Max = max;
    public readonly float Pressure = pressure;
    public readonly bool Port = port;
    public readonly string? TankName = tankName;
    public readonly float TankPressure = tankPressure;
}

[Serializable, NetSerializable]
public sealed class VgPortablePumpPowerMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgPortablePumpDirectionMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgPortablePumpEjectMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgPortablePumpAdjustMessage(float diff) : BoundUserInterfaceMessage
{
    public readonly float Diff = diff;
}
