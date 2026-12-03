using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Machines;

/// <summary>
///     vg13 /obj/machinery/shower (watercloset.dm): click it to turn it on; while on, it washes and wets whatever stands
///     under it every machinery tick, and eases a body's temperature toward the water's. Mist builds up after a while
///     on and lingers a while after it's turned off.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgShowerComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool On;

    /// <summary>vg13 watertemp: cool by default; the panel and a wrench cycle it in vg13.</summary>
    [DataField, AutoNetworkedField]
    public VgShowerTemperature WaterTemperature = VgShowerTemperature.Cool;

    /// <summary>vg13 CLEAN_PROB: the chance, each tick, that each thing under the shower is washed.</summary>
    [DataField]
    public float CleanChance = 0.75f;

    /// <summary>Water each thing under the shower is touched with each tick.</summary>
    [DataField]
    public float WaterPerTick = 10f;

    [ViewVariables]
    public TimeSpan NextTick;

    /// <summary>When the mist appears (5 s after turning on) or clears (25 s after turning off).</summary>
    [ViewVariables]
    public TimeSpan? MistChange;
}

[Serializable, NetSerializable]
public enum VgShowerTemperature : byte
{
    Cool,
    Freezing,
    Hot,
}

[Serializable, NetSerializable]
public enum VgShowerVisuals : byte
{
    On,
    Mist,
}
