using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13 /obj/machinery/sleeper (Sleeper.dm): keeps someone under while a doctor injects them from its panel, and
///     wakes them up again.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class VgSleeperComponent : Component
{
    public const string ContainerId = "vg-sleeper";

    /// <summary>
    ///     vg13 RefreshParts() T: the total rating of its scanning module and two manipulators (3 for basic parts, 12 for
    ///     phasic and pico). It decides the chemicals, how fast it wakes people and whether it injects into crit.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Tier = 3;

    /// <summary>
    ///     vg13 emagged: the overdose prevention system is off, and it injects into crit.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Emagged;

    /// <summary>
    ///     vg13 on: a wake-up cycle is running.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool On;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan WakeAt;

    public EntityUid? WakeUser;

    /// <summary>
    ///     vg13 auto_eject_after: boot the occupant out once they're awake.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool AutoEject = true;

    /// <summary>
    ///     vg13 sedativeblock: for drag_delay after someone's put in, sedatives are refused, and it counts the tries.
    /// </summary>
    [DataField]
    public int SedativeBlock;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan SedativeBlockUntil;

    /// <summary>
    ///     vg13 drag_delay: 2 seconds.
    /// </summary>
    [DataField]
    public TimeSpan DragDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     vg13 amounts.
    /// </summary>
    [DataField]
    public List<int> Amounts = new() { 5, 10, 20 };

    [DataField]
    public SoundSpecifier HissSound = new SoundPathSpecifier("/Audio/_VG/Machines/pressurehiss.ogg",
        AudioParams.Default.WithVolume(-8).WithVariation(0.125f));

    /// <summary>
    ///     vg13 machinery process() rate, which refreshes the panel.
    /// </summary>
    [DataField]
    public TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextProcess;
}

[Serializable, NetSerializable]
public enum VgSleeperUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum VgSleeperVisuals : byte
{
    Occupied,
}

/// <summary>
///     What vg13's sleeper interact() shows.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgSleeperState : BoundUserInterfaceState
{
    public bool On;
    public bool AutoEject;
    public bool HasOccupant;
    public float Health;

    /// <summary>
    ///     0 conscious, 1 unconscious, 2 dead, as vg13's stat.
    /// </summary>
    public int Stat;

    /// <summary>
    ///     The pulse, or null for a mob without a vg13 body (vg13's iscarbon()).
    /// </summary>
    public string? Pulse;

    public bool PulseWarning;
    public float Brute;
    public float Oxygen;
    public float Toxin;
    public float Burn;
    public int Paralysis;
    public List<VgSleeperChemical> Chemicals = new();
    public List<int> Amounts = new();
}

/// <summary>
///     A chemical on the panel: its vg13 name, how much the occupant has, and whether its buttons are dark red (dead,
///     or in crit with no crit injection).
/// </summary>
[Serializable, NetSerializable]
public sealed record VgSleeperChemical(string Id, string Name, float Amount, bool Blocked);

[Serializable, NetSerializable]
public sealed class VgSleeperInjectMessage(string chemical, int amount) : BoundUserInterfaceMessage
{
    public readonly string Chemical = chemical;
    public readonly int Amount = amount;
}

[Serializable, NetSerializable]
public sealed class VgSleeperInfoMessage(string chemical) : BoundUserInterfaceMessage
{
    public readonly string Chemical = chemical;
}

[Serializable, NetSerializable]
public sealed class VgSleeperWakeUpMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgSleeperEjectMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgSleeperToggleAutoEjectMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgSleeperRefreshMessage : BoundUserInterfaceMessage;

/// <summary>
///     vg13 move_inside(): climbing in takes drag_delay.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VgSleeperEnterDoAfterEvent : SimpleDoAfterEvent;
