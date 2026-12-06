using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Doors;

/// <summary>
///     vg13's airlock (code/game/machinery/doors/airlock.dm) on top of SS14's door: main and backup power, the
///     electrify timer, the speed setting and the wires that block opening and closing. Its wires are vg13's 13
///     (code/datums/wires/airlock.dm), shown in SS14's wire window.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgAirlockComponent : Component
{
    /// <summary>vg13 normalspeed: closes itself 15 s after opening, or 2 s when off.</summary>
    [DataField, AutoNetworkedField]
    public bool NormalSpeed = true;

    [DataField]
    public TimeSpan NormalCloseDelay = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan FastCloseDelay = TimeSpan.FromSeconds(2);

    /// <summary>vg13 open(): a cut Open wire stops the door opening, unless forced.</summary>
    [AutoNetworkedField]
    public bool OpenWireCut;

    /// <summary>vg13 close(): a cut Bolts wire stops the door closing, unless forced.</summary>
    [AutoNetworkedField]
    public bool BoltWireCut;

    /// <summary>vg13 autoclose = 0: a cut Speed wire stops the door closing by itself.</summary>
    [AutoNetworkedField]
    public bool AutoCloseCut;

    /// <summary>vg13 secondsMainPowerLost: counts down only while both main power wires are whole.</summary>
    [ViewVariables]
    public float MainPowerLost;

    /// <summary>vg13 secondsBackupPowerLost: counts down only while both backup power wires are whole.</summary>
    [ViewVariables]
    public float BackupPowerLost;

    /// <summary>vg13 secondsElectrified == -1: electrified until the wire is mended.</summary>
    [ViewVariables]
    public bool ElectrifiedForever;

    /// <summary>vg13 secondsElectrified > 0: electrified until then.</summary>
    [ViewVariables]
    public TimeSpan ElectrifiedUntil;

    /// <summary>A pulsed AI Control wire turns AI control back on a second later.</summary>
    [ViewVariables]
    public TimeSpan? AiRestoreAt;

    /// <summary>The ID Scan wire turned the access reader off (so mending it doesn't undo an emag).</summary>
    [ViewVariables]
    public bool ReaderDisabledByWire;

    /// <summary>vg13 hasShocked: one shock a second.</summary>
    [ViewVariables]
    public TimeSpan NextShock;
}

/// <summary>vg13's airlock wires, in code/datums/wires/airlock.dm's order.</summary>
public enum VgAirlockWire : byte
{
    IdScan,
    MainPower,
    BackupPower,
    Bolts,
    Open,
    AiControl,
    Electrify,
    Safety,
    Speed,
    Lights,
    OnOpen,
}

/// <summary>The six status lines of vg13's airlock wire window, as lights.</summary>
[Serializable, NetSerializable]
public enum VgAirlockWireKey : byte
{
    Bolts,
    BoltLights,
    TestLight,
    AiControl,
    CheckWiring,
    CheckTiming,
}
