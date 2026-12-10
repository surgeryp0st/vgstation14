using Content.Shared.Atmos;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/compressor (code/modules/power/turbine.dm): the inlet stage of a gas turbine. It draws gas from
///     the tile it faces into itself; the turbine behind it turns that gas's heat into its speed.
/// </summary>
[RegisterComponent]
public sealed partial class VgCompressorComponent : Component
{
    [DataField]
    public bool Starter;

    [ViewVariables]
    public float Rpm;

    [ViewVariables]
    public float RpmTarget;

    /// <summary>vg13 capacity: how much gas a spin lets through to the turbine.</summary>
    [DataField]
    public float Capacity = 1e6f;

    [ViewVariables]
    public GasMixture Gas = new(Atmospherics.CellVolume);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

/// <summary>vg13 /obj/machinery/power/turbine: puts out power by the compressor's speed and lets its gas out ahead.</summary>
[RegisterComponent]
public sealed partial class VgTurbineComponent : Component
{
    /// <summary>vg13 lastgen: watts last tick.</summary>
    [ViewVariables]
    public float LastGen;
}

/// <summary>vg13 /obj/machinery/computer/turbine_computer: the compressor and vent doors with its ID tag.</summary>
[RegisterComponent]
public sealed partial class VgTurbineComputerComponent : Component
{
    [ViewVariables]
    public bool DoorsOpen;
}

[Serializable, NetSerializable]
public enum VgTurbineVisuals : byte
{
    /// <summary>The compressor's comp-o overlay, 0 (none) to 4; the turbine's turb-o, 0 or 1.</summary>
    Spin,
}
