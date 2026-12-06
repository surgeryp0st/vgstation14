using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13 /obj/machinery/atmospherics/unary/cryo_cell (cryo.dm): a tank of gas from the pipes that chills its occupant
///     until they sleep and heal, and drips 1 unit at a time from its beaker into them.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class VgCryoCellComponent : Component
{
    public const string ContainerId = "vg-cryo-cell";
    public const string BeakerContainerId = "vg-cryo-beaker";

    /// <summary>
    ///     vg13 on.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool On;

    /// <summary>
    ///     vg13 ejecting: the 4 second body temperature regulation cycle before a cold occupant comes out.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Ejecting;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EjectAt;

    public EntityUid? Ejector;

    [DataField]
    public TimeSpan EjectDelay = TimeSpan.FromSeconds(4);

    /// <summary>
    ///     vg13 AltClick() by the occupant: "This will take thirty seconds."
    /// </summary>
    [DataField]
    public TimeSpan SelfEjectDelay = TimeSpan.FromSeconds(30);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan SelfEjectAt;

    public EntityUid? SelfEjecting;

    /// <summary>
    ///     vg13 current_heat_capacity: the cell's own heat capacity, which pulls its gas toward 20 C.
    /// </summary>
    [DataField]
    public float HeatCapacity = 50;

    [DataField]
    public TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextProcess;

    [DataField]
    public string PortName = "port";

    [DataField]
    public SoundSpecifier HissSound = new SoundPathSpecifier("/Audio/_VG/Machines/pressurehiss.ogg",
        AudioParams.Default.WithVolume(-8f).WithVariation(0.125f));
}

/// <summary>
///     On whoever floats in a vg13 cryo cell: they don't breathe, the cell's gas is their air, and the client draws them
///     bobbing 20 pixels up in the tube.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgInsideCryoCellComponent : Component;

[Serializable, NetSerializable]
public enum VgCryoCellVisuals : byte
{
    On,

    /// <summary>
    ///     The health monitor's RSI state, or an empty string for none.
    /// </summary>
    Monitor,

    /// <summary>
    ///     vg13 "nomix": on, with no beaker or an empty one.
    /// </summary>
    NoMix,
}

[Serializable, NetSerializable]
public enum VgCryoCellLayers : byte
{
    Base,
    Monitor,
    NoMix,
}

[Serializable, NetSerializable]
public enum VgCryoCellUiKey : byte
{
    Key,
}

/// <summary>
///     vg13 ui_interact() data for cryo.tmpl.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgCryoCellState : BoundUserInterfaceState
{
    public bool On;
    public bool Ejecting;
    public bool HasOccupant;
    public bool HasContents;
    public string OccupantName = string.Empty;
    public int Stat;
    public float Health;
    public float MaxHealth;
    public float MinHealth;
    public float Brute;
    public float Oxygen;
    public float Toxin;
    public float Burn;
    public float BodyTemperature;
    public float CellTemperature;
    public bool HasBeaker;
    public string? BeakerLabel;
    public float BeakerVolume;
}

[Serializable, NetSerializable]
public sealed class VgCryoCellSwitchMessage(bool on) : BoundUserInterfaceMessage
{
    public readonly bool On = on;
}

[Serializable, NetSerializable]
public sealed class VgCryoCellEjectOccupantMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgCryoCellEjectBeakerMessage : BoundUserInterfaceMessage;
