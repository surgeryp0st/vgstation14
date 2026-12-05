using Robust.Shared.Maths;
using Content.Shared._VG.Genetics;
using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Cloning;

/// <summary>
///     vg13 /obj/machinery/cloning/clonepod: grows a clone from a cloning console's record, healing its genetic damage
///     until it reaches a random health and comes out.
/// </summary>
[RegisterComponent]
public sealed partial class VgCloningPodComponent : Component
{
    public const string ContainerId = "vg-clone-pod";

    /// <summary>vg13 CLONE_BIOMASS: biomass a clone takes.</summary>
    public const int CloneBiomass = 150;

    /// <summary>vg13 BIOMASS_CHUNK: biomass a piece of meat gives.</summary>
    public const int BiomassChunk = 50;

    [DataField]
    public int Biomass;

    /// <summary>vg13 heal_level: the clone comes out at this health (rand(10, 40), 100 when upgraded).</summary>
    [DataField]
    public int HealLevel;

    [DataField]
    public bool Locked;

    /// <summary>vg13 mess: full of an exploded clone, to be cleaned out by ejecting.</summary>
    [DataField]
    public bool Mess;

    [DataField]
    public bool Working;

    /// <summary>vg13 eject_wait: nobody comes out for 3 s after a clone starts.</summary>
    [ViewVariables]
    public TimeSpan EjectWaitUntil;

    /// <summary>vg13 time_coeff: the scanning modules' ratings over 2.</summary>
    [DataField]
    public float TimeCoeff = 1;

    /// <summary>vg13 resource_efficiency: the manipulators' ratings over 2.</summary>
    [DataField]
    public float ResourceEfficiency = 1;

    /// <summary>vg13 upgraded: full T4 parts, perfect clones.</summary>
    [DataField]
    public bool Upgraded;

    /// <summary>vg13 machinery process() rate.</summary>
    [DataField]
    public TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public TimeSpan NextProcess;

    /// <summary>vg13 output_dir: set with a multitool, clones and gibs come out on that side (onto a conveyor, say).</summary>
    [DataField]
    public Direction? OutputDir;

    [DataField]
    public SoundSpecifier BiomassSound = new SoundPathSpecifier("/Audio/_VG/Machines/juicerfast.ogg");

    [DataField]
    public SoundSpecifier SuckSound = new SoundPathSpecifier("/Audio/_VG/Machines/juicer.ogg");
}

/// <summary>vg13 mind.suiciding: on a mind whose body killed itself. Its body can't be scanned for cloning.</summary>
[RegisterComponent]
public sealed partial class VgSuicidedComponent : Component;

/// <summary>Marks a clone growing in a pod: vg13 nobreath, so it doesn't suffocate in there.</summary>
[RegisterComponent]
public sealed partial class VgInsideClonePodComponent : Component;

[Serializable, NetSerializable]
public enum VgCloningPodVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum VgCloningPodState : byte
{
    Idle,
    Cloning,
    Emagged,
    Mess,
}

/// <summary>
///     vg13 /obj/machinery/computer/cloning: scans people in the DNA modifiers beside it into records, and clones
///     them in the pods around it.
/// </summary>
[RegisterComponent]
public sealed partial class VgCloningConsoleComponent : Component
{
    public const string DiskId = "vg-cloning-console-disk";

    /// <summary>vg13 CLONEPODRANGE.</summary>
    public const float PodRange = 7;

    [ViewVariables]
    public List<EntityUid> Scanners = new();

    [ViewVariables]
    public List<EntityUid> Pods = new();

    [DataField]
    public string Temp = string.Empty;

    [DataField]
    public string ScanTemp = "Scanner unoccupied";

    /// <summary>vg13 menu: 1 main, 2 records, 3 a record, 4 deleting it.</summary>
    [DataField]
    public int Menu = 1;

    [DataField]
    public List<VgDnaRecord> Records = new();

    [ViewVariables]
    public VgDnaRecord? ActiveRecord;

    [DataField]
    public bool Emagged;

    /// <summary>vg13 loading: the two seconds of a scan.</summary>
    [ViewVariables]
    public TimeSpan LoadingUntil;

    [ViewVariables]
    public EntityUid? Scanning;

    [ViewVariables]
    public TimeSpan NextUpdate;
}

[Serializable, NetSerializable]
public enum VgCloningConsoleUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum VgCloningConsoleVisuals : byte
{
    Scanning,
    Pod,
}

[Serializable, NetSerializable]
public enum VgCloningConsoleAction : byte
{
    Refresh,
    Scan,
    Lock,
    ViewRecord,
    DeleteRecord,
    LoadDisk,
    EjectDisk,
    SaveDisk,
    Clone,
    Menu,
    ChangeName,
    ChangeSpecies,
}

[Serializable, NetSerializable]
public sealed class VgCloningConsoleMessage(VgCloningConsoleAction action, int a = 0, string? text = null)
    : BoundUserInterfaceMessage
{
    public readonly VgCloningConsoleAction Action = action;
    public readonly int A = a;
    public readonly string? Text = text;
}

[Serializable, NetSerializable]
public sealed record VgCloningScannerInfo(bool Locked, string? Occupant);

/// <summary>vg13 attack_hand()'s page.</summary>
[Serializable, NetSerializable]
public sealed class VgCloningConsoleState : BoundUserInterfaceState
{
    public int Menu = 1;
    public string Temp = string.Empty;
    public string ScanTemp = string.Empty;
    public bool Loading;
    public List<VgCloningScannerInfo> Scanners = new();
    public List<int> PodBiomass = new();
    public List<string> Records = new();
    public bool HasActive;
    public string ActiveName = string.Empty;
    public string ActiveUI = string.Empty;
    public string ActiveSE = string.Empty;
    public bool HasDisk;
    public bool BiomassFound;
    public bool Emagged;
    public List<string> Species = new();
}
