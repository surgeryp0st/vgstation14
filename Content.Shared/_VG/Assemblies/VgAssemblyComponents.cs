using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Assemblies;

/// <summary>
///     vg13's assembly (code/modules/assembly/assembly.dm): a small device that is secured or ready to attach,
///     activates when used or pulsed, and pulses what it's connected to. Here that is a wire it was attached to in a
///     machine's wire window (vg13's datum/wires assemblies). Assembly holders come later.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgAssemblyComponent : Component
{
    /// <summary>vg13 secured: a screwdriver switches it between ready and attachable.</summary>
    [DataField, AutoNetworkedField]
    public bool Secured = true;

    /// <summary>vg13 silent: no ticks or beeps.</summary>
    [DataField]
    public bool Silent;

    /// <summary>vg13 cooldown: activations closer together than this are ignored.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public TimeSpan CooldownEnd;

    /// <summary>vg13 wires: what it reacts to and what it pulses. Set by each kind's system.</summary>
    [ViewVariables]
    public VgAssemblyWires Wires = VgAssemblyWires.Receive | VgAssemblyWires.Pulse;

    /// <summary>vg13 connected: the machine whose wire it's attached to.</summary>
    [ViewVariables]
    public EntityUid? WiredTo;

    /// <summary>The id of that wire in the machine's WiresComponent.</summary>
    [ViewVariables]
    public int WireId;
}

[Flags]
public enum VgAssemblyWires : byte
{
    None = 0,
    /// <summary>vg13 WIRE_RECEIVE: a pulse from the holder activates it.</summary>
    Receive = 1,
    /// <summary>vg13 WIRE_PULSE: it pulses the holder.</summary>
    Pulse = 2,
    /// <summary>vg13 WIRE_PULSE_SPECIAL.</summary>
    PulseSpecial = 4,
    /// <summary>vg13 WIRE_RADIO_RECEIVE: a radio signal activates it.</summary>
    RadioReceive = 8,
    /// <summary>vg13 WIRE_RADIO_PULSE.</summary>
    RadioPulse = 16,
}

/// <summary>vg13 /obj/item/device/assembly/signaler: sends and receives signals on a frequency and code.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgSignalerComponent : Component
{
    /// <summary>vg13 frequency, in tenths: 1457 is 145.7.</summary>
    [DataField, AutoNetworkedField]
    public int Frequency = 1457;

    /// <summary>vg13 code, 1 to 100.</summary>
    [DataField, AutoNetworkedField]
    public int Code = 30;

    /// <summary>vg13 autosignal: used in hand, it sends at once instead of showing the window.</summary>
    [DataField, AutoNetworkedField]
    public bool AutoSignal;

    /// <summary>vg13 deadman: "Threaten to push the button!"</summary>
    [ViewVariables]
    public bool Deadman;

    [DataField]
    public SoundSpecifier SendSound = new SoundPathSpecifier("/Audio/_VG/Items/assemblytick2.ogg");
}

/// <summary>vg13 /obj/item/device/assembly/timer.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgAssemblyTimerComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Timing;

    /// <summary>Seconds left (vg13 time, 0 to 600).</summary>
    [DataField, AutoNetworkedField]
    public int Time = 10;

    /// <summary>vg13 default_time: what the time goes back to after the countdown.</summary>
    [DataField]
    public int DefaultTime = 10;

    /// <summary>vg13 repeat: pulse and count down again.</summary>
    [DataField]
    public bool Repeat;

    /// <summary>vg13 speedsup: the ticks speed up (and rise in pitch) in the last 3 seconds.</summary>
    [DataField]
    public VgTimerSpeedup Speedup = VgTimerSpeedup.SpeedAndPitch;

    [ViewVariables]
    public TimeSpan NextSecond;

    [ViewVariables]
    public TimeSpan NextTick;

    [ViewVariables]
    public int TickStep;

    [ViewVariables]
    public float TickPitch = 1f;

    [DataField]
    public SoundSpecifier TickSound = new SoundPathSpecifier("/Audio/_VG/Items/assemblytick2.ogg");

    [DataField]
    public SoundSpecifier FastTickSound = new SoundPathSpecifier("/Audio/_VG/Items/assemblytick1.ogg");
}

public enum VgTimerSpeedup : byte
{
    None,
    Speed,
    SpeedAndPitch,
}

/// <summary>vg13 /obj/item/device/assembly/prox_sensor.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgProxSensorComponent : Component
{
    /// <summary>vg13 scanning: armed.</summary>
    [DataField, AutoNetworkedField]
    public bool Scanning;

    /// <summary>vg13 timing: counting down to arm (or disarm).</summary>
    [DataField, AutoNetworkedField]
    public bool Timing;

    [DataField, AutoNetworkedField]
    public int Time = 10;

    [DataField]
    public int DefaultTime = 10;

    /// <summary>vg13 range, 1 to 5 tiles.</summary>
    [DataField]
    public int Range = 2;

    /// <summary>vg13 constant_pulse: pulse while something is there, or only when it comes and goes.</summary>
    [DataField]
    public bool ConstantPulse = true;

    [ViewVariables]
    public bool InProximity;

    [ViewVariables]
    public TimeSpan NextSecond;

    [ViewVariables]
    public TimeSpan NextScan;

    [ViewVariables]
    public TimeSpan NextAdjacentCheck;
}

/// <summary>vg13 /obj/item/device/assembly/voice: records a phrase and pulses when it's said.</summary>
[RegisterComponent]
public sealed partial class VgVoiceAnalyzerComponent : Component
{
    [DataField]
    public bool Listening;

    /// <summary>vg13 recorded: the activation message. Empty: any speech.</summary>
    [DataField]
    public string Recorded = string.Empty;

    /// <summary>vg13 muted (a multitool): it says nothing.</summary>
    [DataField]
    public bool Muted;
}

/// <summary>vg13 /obj/item/device/assembly/igniter.</summary>
[RegisterComponent]
public sealed partial class VgIgniterAssemblyComponent : Component
{
}

/// <summary>vg13 /obj/item/device/assembly/infra: a beam that pulses when something crosses it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgInfraredComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool On;

    /// <summary>vg13 visible: a visible beam, or an infrared one.</summary>
    [DataField, AutoNetworkedField]
    public bool Visible = true;

    /// <summary>vg13 dir: where the lens faces.</summary>
    [DataField, AutoNetworkedField]
    public Direction Direction = Direction.South;

    [ViewVariables]
    public List<EntityUid> Beam = new();

    [ViewVariables]
    public TimeSpan NextRefresh;

    /// <summary>vg13 /obj/effect/beam max_range is unlimited; this keeps a beam down a long hall finite.</summary>
    [DataField]
    public int MaxRange = 64;
}

/// <summary>A tile of an infrared beam.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgInfraredBeamComponent : Component
{
    [ViewVariables]
    public EntityUid Emitter;

    [AutoNetworkedField]
    public bool Visible = true;
}

/// <summary>The assemblies attached to a machine's wires (vg13 datum/wires assemblies).</summary>
[RegisterComponent]
public sealed partial class VgWireAssembliesComponent : Component
{
    public const string ContainerId = "vg_wire_assemblies";

    /// <summary>Wire id to the assembly on it.</summary>
    [ViewVariables]
    public Dictionary<int, EntityUid> Attached = new();
}

[Serializable, NetSerializable]
public enum VgAssemblyVisuals : byte
{
    Secured,
    Timing,
    Scanning,
    On,
    AutoSignal,
}
