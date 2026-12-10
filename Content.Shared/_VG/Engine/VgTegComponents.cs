// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/power/generator (generator.dm), the thermoelectric generator: between two circulators, it
///     exchanges heat between the gas they pass and turns some of it into power.
/// </summary>
[RegisterComponent]
public sealed partial class VgTegComponent : Component
{
    /// <summary>vg13 thermal_efficiency.</summary>
    [DataField]
    public float ThermalEfficiency = 0.65f;

    /// <summary>vg13 circ1 and circ2: west and east, or north and south.</summary>
    [ViewVariables]
    public EntityUid? Circ1, Circ2;

    /// <summary>vg13 last_gen, in watts.</summary>
    [ViewVariables]
    public float LastGen;

    /// <summary>vg13 lastgenlev: the meter, 0 to 11.</summary>
    [ViewVariables]
    public int LastGenLevel;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

/// <summary>
///     vg13 /obj/machinery/atmospherics/binary/circulator: passes gas from its inlet (behind it) to its outlet (the way
///     it faces) through a thermoelectric generator; lube in it gives the generator more power.
/// </summary>
[RegisterComponent]
public sealed partial class VgCirculatorComponent : Component
{
    public const string Solution = "circulator";

    [ViewVariables]
    public EntityUid? Generator;

    /// <summary>vg13 kinetic_efficiency and volume_ratio, for the turbine's stored energy.</summary>
    [DataField]
    public float KineticEfficiency = 0.04f;

    [DataField]
    public float VolumeRatio = 0.2f;

    [ViewVariables]
    public float RecentMoles, LastPressureDelta, VolumeCapacityUsed, StoredEnergy;

    [ViewVariables]
    public TimeSpan LastTransfer;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

[Serializable, NetSerializable]
public enum VgTegVisuals : byte
{
    Operable,
    Level,
}

[Serializable, NetSerializable]
public enum VgCirculatorVisuals : byte
{
    /// <summary>0 no generator (circ-p), 1 still, 2 slow, 3 running.</summary>
    State,
}

[Serializable, NetSerializable]
public enum VgTegUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed record VgCirculatorReading(int FlowCap, float InPressure, float InTemp, float OutPressure, float OutTemp);

[Serializable, NetSerializable]
public sealed class VgTegState(bool vertical, string output, VgCirculatorReading? first, VgCirculatorReading? second)
    : BoundUserInterfaceState
{
    public readonly bool Vertical = vertical;
    public readonly string Output = output;
    public readonly VgCirculatorReading? First = first;
    public readonly VgCirculatorReading? Second = second;
}
