using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Genetics;

/// <summary>
///     vg13 /obj/machinery/dna_scannernew, the DNA modifier: holds someone for the DNA modifier console (and, later,
///     the cloning console) next to it, and a beaker of rejuvenators.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgDnaScannerComponent : Component
{
    public const string ContainerId = "vg-dna-scanner";
    public const string BeakerId = "vg-dna-scanner-beaker";

    /// <summary>vg13 locked: nobody gets out, by moving or being ejected.</summary>
    [DataField, AutoNetworkedField]
    public bool Locked;

    /// <summary>vg13 injector_cooldown: 150 deciseconds, less 15 per part rating.</summary>
    [DataField]
    public TimeSpan InjectorCooldown = TimeSpan.FromSeconds(15);

    /// <summary>vg13 attackby(): only beakers of this volume or less fit.</summary>
    [DataField]
    public float MaxBeakerVolume = 100;
}

[Serializable, NetSerializable]
public enum VgDnaScannerVisuals : byte
{
    Occupied,
}

/// <summary>
///     vg13 /obj/machinery/computer/scan_consolenew, the DNA modifier access console.
/// </summary>
[RegisterComponent]
public sealed partial class VgDnaConsoleComponent : Component
{
    public const string DiskId = "vg-dna-console-disk";

    [ViewVariables]
    public EntityUid? Scanner;

    [DataField]
    public string Menu = "ui";

    [DataField]
    public int SelectedUIBlock = 1, SelectedUISubblock = 1, SelectedUITarget = 1;

    [DataField]
    public int SelectedSEBlock = 1, SelectedSESubblock = 1;

    /// <summary>vg13 radiation_duration: 2 to 20 seconds, in steps of 2.</summary>
    [DataField]
    public int RadiationDuration = 2;

    /// <summary>vg13 radiation_intensity: 1 to 10.</summary>
    [DataField]
    public int RadiationIntensity = 1;

    [DataField]
    public List<VgDnaRecord> Buffers = new() { new(), new(), new() };

    [DataField]
    public List<VgBlockLabel> Labels = new();

    /// <summary>vg13 spawn(250) setInjectorReady(): the first injector is ready 25 s after the console is built.</summary>
    [DataField]
    public TimeSpan FirstInjectorDelay = TimeSpan.FromSeconds(25);

    [ViewVariables]
    public TimeSpan InjectorReadyAt;

    /// <summary>vg13 irradiating: until when the console is busy pulsing (nothing else can be done).</summary>
    [ViewVariables]
    public TimeSpan IrradiatingUntil;

    /// <summary>What happens when the pulse ends.</summary>
    [ViewVariables]
    public Action? Pending;

    /// <summary>vg13 lock_state: the lock as it was before the pulse locked the scanner.</summary>
    [ViewVariables]
    public bool LockState;

    [DataField]
    public EntProtoId Injector = "VgDnaInjector";
}

/// <summary>
///     vg13 /obj/item/weapon/disk/data: a DNA record, the console's block labels and a write-protect tab.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgDataDiskComponent : Component
{
    [DataField, AutoNetworkedField]
    public VgDnaRecord? Record;

    [DataField, AutoNetworkedField]
    public List<VgBlockLabel> Labels = new();

    [DataField, AutoNetworkedField]
    public bool ReadOnly;

    /// <summary>A premade disk's identity blocks (vg13 demo disk), filled in on map init.</summary>
    [DataField]
    public List<int>? PresetUI;

    /// <summary>A premade disk's structural blocks, the rest random up to 1024 (vg13 monkey disk).</summary>
    [DataField]
    public List<int>? PresetSE;

    /// <summary>A premade disk's monkey block on.</summary>
    [DataField]
    public bool PresetMonkey;
}

/// <summary>
///     vg13 /obj/item/weapon/dnainjector: a DNA record (or one block of it) to inject.
/// </summary>
[RegisterComponent]
public sealed partial class VgDnaInjectorComponent : Component
{
    [DataField]
    public VgDnaRecord? Record;

    /// <summary>vg13 block: 0 injects the whole record, otherwise just this block.</summary>
    [DataField]
    public int Block;

    [DataField]
    public int Uses = 1;

    /// <summary>vg13 nofail: genes turn on whatever their activation odds.</summary>
    [DataField]
    public bool NoFail;

    /// <summary>A premade injector's gene: its block is looked up when the round's blocks are known.</summary>
    [DataField]
    public ProtoId<VgGenePrototype>? Gene;

    /// <summary>The value a premade injector sets the block to: vg13 0xFFF to turn it on, 0x001 off.</summary>
    [DataField]
    public int Value = VgDna.MaxValue;

    /// <summary>vg13 do_after(user, M, 5 SECONDS).</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(5);
}

[Serializable, NetSerializable]
public enum VgDnaConsoleUiKey : byte
{
    Key,
}

/// <summary>vg13 Topic() hrefs.</summary>
[Serializable, NetSerializable]
public enum VgDnaConsoleAction : byte
{
    SelectMenu,
    ToggleLock,
    PulseRadiation,
    RadiationDuration,
    RadiationIntensity,
    ChangeUITarget,
    SelectUIBlock,
    PulseUIRadiation,
    InjectRejuvenators,
    SelectSEBlock,
    PulseSERadiation,
    EjectBeaker,
    ChangeBlockLabel,
    CopyLabelsFromDisk,
    CopyLabelsToDisk,
    EjectOccupant,
    WipeDisk,
    EjectDisk,
    SaveUI,
    SaveUIAndUE,
    SaveSE,
    Clear,
    ChangeLabel,
    Transfer,
    CreateInjector,
    LoadDisk,
    SaveDisk,
}

[Serializable, NetSerializable]
public sealed class VgDnaConsoleMessage(VgDnaConsoleAction action, int a = 0, int b = 0, string? text = null, Color? color = null)
    : BoundUserInterfaceMessage
{
    public readonly VgDnaConsoleAction Action = action;
    public readonly int A = a;
    public readonly int B = b;
    public readonly string? Text = text;
    public readonly Color? Color = color;
}

/// <summary>vg13 ui_interact()'s data.</summary>
[Serializable, NetSerializable]
public sealed class VgDnaConsoleState : BoundUserInterfaceState
{
    public string Menu = "ui";
    public bool HasOccupant;
    public string OccupantName = string.Empty;

    /// <summary>vg13 stat: 0 conscious, 1 unconscious, 2 dead.</summary>
    public int OccupantStat;

    public bool Viable;
    public float Health, MaxHealth = 100, MinHealth = -100;
    public float Radiation;
    public string UniqueEnzymes = string.Empty;
    public List<int> UI = new();
    public List<int> SE = new();

    public int SelectedUIBlock, SelectedUISubblock, SelectedUITarget;
    public int SelectedSEBlock, SelectedSESubblock;
    public int RadiationDuration, RadiationIntensity;

    public List<VgDnaRecord> Buffers = new();
    public List<VgBlockLabel> Labels = new();

    public bool HasDisk, DiskReadOnly;
    public VgDnaRecord? Disk;

    public bool Locked;
    public float Irradiating;
    public bool InjectorReady;

    public bool BeakerLoaded;
    public string BeakerLabel = string.Empty;
    public float BeakerVolume;
}

/// <summary>vg13 dnainjector attack(): the five-second injection.</summary>
[Serializable, NetSerializable]
public sealed partial class VgDnaInjectDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

/// <summary>
///     vg13 /obj/item/weapon/dnascrambler: a new name and a scrambled identity, then it's just a syringe.
/// </summary>
[RegisterComponent]
public sealed partial class VgDnaScramblerComponent : Component
{
    /// <summary>vg13 do_mob(user, M, 30): three seconds on someone else, none on yourself.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    /// <summary>vg13: a harmless empty syringe is left in hand.</summary>
    [DataField]
    public EntProtoId Spent = "Syringe";
}

[Serializable, NetSerializable]
public sealed partial class VgDnaScrambleDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;
