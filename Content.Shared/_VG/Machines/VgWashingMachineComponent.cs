using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Machines;

/// <summary>
///     vg13 wash_state, numbered as in vg13 (the sprite states are wm_[state][panel]).
/// </summary>
[Serializable, NetSerializable]
public enum VgWashState : byte
{
    EmptyOpen = 1,
    EmptyClosed = 2,
    FullOpen = 3,
    FullClosed = 4,
    Running = 5,
    BloodOpen = 6,
    BloodClosed = 7,
    BloodRunning = 8,
}

[Serializable, NetSerializable]
public enum VgWashingMachineVisuals : byte
{
    State,
}

/// <summary>
///     vg13's washing machine (code/game/machinery/washing_machine.dm): put clothes in, close it, start it, and twenty
///     seconds later they come out clean. Small animals fit too, and don't come out in one piece.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(VgWashingMachineSystem))]
public sealed partial class VgWashingMachineComponent : Component
{
    public const string ContainerId = "vg_washing_machine";

    /// <summary>
    ///     vg13 crayon: one crayon put in to dye the wash.
    /// </summary>
    public const string CrayonContainerId = "vg_washing_machine_crayon";

    [DataField, AutoNetworkedField]
    public VgWashState State = VgWashState.EmptyOpen;

    /// <summary>
    ///     vg13 contents.len &lt; 5 * size_coefficient, with a tier 1 matter bin.
    /// </summary>
    [DataField]
    public int Capacity = 5;

    /// <summary>
    ///     vg13 sleep(20 SECONDS * speed_coefficient), with a tier 1 manipulator.
    /// </summary>
    [DataField]
    public TimeSpan WashTime = TimeSpan.FromSeconds(20);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan FinishAt;

    /// <summary>
    ///     vg13 gibs_ready: something alive went through a wash, and opening the door finishes it off.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool GibsReady;
}
