using Content.Shared.Access;
using Robust.Shared.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Research;

/// <summary>
///     vg13 /datum/research: tech levels and known designs, held by each R&amp;D console, server and fabricator.
/// </summary>
public sealed class VgResearchData
{
    public readonly Dictionary<string, int> Tech = new();
    public readonly HashSet<string> Designs = new();

    /// <summary>vg13 reliability_mod, raised by analyzing failed prototypes.</summary>
    public readonly Dictionary<string, int> ReliabilityMod = new();

    /// <summary>vg13 alphabetsort.</summary>
    public bool AlphabetSort;

    public int Level(string tech) => Tech.GetValueOrDefault(tech);
}

/// <summary>vg13 /obj/machinery/computer/rdconsole: research, disks, and control of the machines in its area.</summary>
[RegisterComponent]
public sealed partial class VgRdConsoleComponent : Component
{
    /// <summary>vg13 id: which servers it may upload to and download from (1 core, 2 robotics, 3 MoMMI, 4 mechanic, 5 pod).</summary>
    [DataField]
    public int ConsoleId;

    /// <summary>vg13 sync: off, it stays out of network syncs.</summary>
    [DataField]
    public bool Sync = true;

    /// <summary>The menu shown (vg13 screen).</summary>
    public string Screen = "main";

    /// <summary>Work in progress ("Updating Database...."): the screen shown until it ends.</summary>
    public TimeSpan? BusyUntil;
    public string? BusyScreen;
    public string? AfterBusy;
    public Action? OnDone;

    public VgResearchData Files = new();

    /// <summary>Links to the machines in its area on its first update (vg13 initialize()).</summary>
    public bool LinkPending;

    public EntityUid? Analyzer;
    public EntityUid? Protolathe;
    public EntityUid? Imprinter;

    /// <summary>Other machines linked to it (vg13 linked_machines: the exosuit fabricator).</summary>
    public readonly HashSet<EntityUid> Linked = new();

    /// <summary>Categories hidden in the protolathe and imprinter menus.</summary>
    public readonly HashSet<string> FilteredLathe = new();
    public readonly HashSet<string> FilteredImprinter = new();

    /// <summary>vg13 emagged: no access needed.</summary>
    public bool Emagged;

    public const string DiskSlot = "vg_rd_disk";
}

/// <summary>vg13 /obj/machinery/r_n_d/destructive_analyzer: destroys an item to learn its origin tech.</summary>
[RegisterComponent]
public sealed partial class VgDestructiveAnalyzerComponent : Component
{
    public const string Container = "vg_analyzer";

    /// <summary>vg13 busy: loading or deconstructing.</summary>
    public TimeSpan BusyUntil;

    public EntityUid? Console;
}

/// <summary>The kind of fabricator, for the console and design build types.</summary>
public enum VgFabricatorKind : byte
{
    Protolathe,
    Imprinter,

    /// <summary>vg13 /obj/machinery/r_n_d/fabricator/mech: its own window and research, synced from its console.</summary>
    MechFab,
}

/// <summary>vg13 /obj/machinery/r_n_d/fabricator (protolathe, circuit imprinter): builds designs from its materials.</summary>
[RegisterComponent]
public sealed partial class VgFabricatorComponent : Component
{
    [DataField]
    public VgFabricatorKind Kind = VgFabricatorKind.Protolathe;

    /// <summary>vg13 max_material_storage before matter bins (562500 protolathe, 75000 a matter bin's rating for the imprinter).</summary>
    [DataField]
    public int BaseStorage = 562500;

    /// <summary>vg13 allowed_materials; empty for all.</summary>
    [DataField]
    public HashSet<ProtoId<VgResearchMaterialPrototype>> Allowed = new();

    /// <summary>vg13 build_time: the build time per 100 cm3 of material, in deciseconds.</summary>
    [DataField]
    public float BuildTime = 1;

    /// <summary>vg13 start_end_anims.</summary>
    [DataField]
    public bool StartEndAnimations;

    /// <summary>The solution reagents are poured into (the imprinter's beakers), if any.</summary>
    [DataField]
    public string? Solution;

    /// <summary>Stored materials, in cm3.</summary>
    public readonly Dictionary<string, int> Materials = new();

    public int MaxStorage;
    public float ResourceCoeff = 1;
    public float TimeCoeff = 1;

    public readonly List<string> Queue = new();

    /// <summary>vg13 stopped: the queue is held.</summary>
    public bool Stopped = true;

    public string? Building;
    public TimeSpan BuildEnd;
    public TimeSpan NextBuild;

    /// <summary>vg13's innate research (each fabricator's own files: level 1 of everything).</summary>
    public VgResearchData Files = new();

    public EntityUid? Console;

    /// <summary>vg13 busy while sheets go in.</summary>
    public TimeSpan BusyUntil;

    /// <summary>vg13 part_sets: the categories of a fabricator with its own window, in order; others go in Misc.</summary>
    [DataField]
    public List<string> PartSets = new();

    /// <summary>The menu its own window shows (vg13 screen).</summary>
    [DataField]
    public int Screen = 1;

    /// <summary>vg13 sync: when the console's research arrives.</summary>
    public TimeSpan? SyncAt;
}

/// <summary>vg13 /obj/machinery/r_n_d/server: holds the research consoles sync with; heats its room.</summary>
[RegisterComponent]
public sealed partial class VgRdServerComponent : Component
{
    [DataField]
    public int ServerId;

    [DataField]
    public HashSet<int> Upload = new();

    [DataField]
    public HashSet<int> Download = new();

    /// <summary>vg13 server/centcom: backs up everything, never heats or breaks.</summary>
    [DataField]
    public bool Centcom;

    public VgResearchData Files = new();

    /// <summary>vg13 health: 100, falling above 40 C, rising below 0 C.</summary>
    public int Health = 100;

    /// <summary>vg13 heat_gen and delay.</summary>
    public float HeatGen = 100;
    public int Delay = 10;
    public bool Disabled;

    public TimeSpan NextProcess;
}

/// <summary>vg13 /obj/machinery/computer/rdservercontrol: server access lists, data management.</summary>
[RegisterComponent]
public sealed partial class VgRdServerControlComponent : Component
{
    public string Screen = "main";
    public EntityUid? Server;
    public bool Emagged;
}

/// <summary>vg13 /obj/item/weapon/disk/tech_disk: one tech path at a level.</summary>
[RegisterComponent]
public sealed partial class VgTechDiskComponent : Component
{
    [DataField]
    public ProtoId<VgTechPrototype>? Tech;

    [DataField]
    public int Level;
}

/// <summary>vg13 /obj/item/weapon/disk/design_disk: one design.</summary>
[RegisterComponent]
public sealed partial class VgDesignDiskComponent : Component
{
    [DataField]
    public ProtoId<VgDesignPrototype>? Design;
}

/// <summary>
///     An R&amp;D machine's look: vg13's icon_state is <see cref="BaseState"/> plus a suffix the server sets ("_ani"
///     building, "_l" loaded, ...), "_t" with the panel open, "_link" over it while linked to a console.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgRdMachineComponent : Component
{
    [DataField(required: true)]
    public string BaseState = string.Empty;
}

[Serializable, NetSerializable]
public enum VgRdMachineVisuals : byte
{
    /// <summary>The icon state suffix: "", "_l", "_ani", ...</summary>
    State,
    Linked,
    Overlay,
}

[Serializable, NetSerializable]
public enum VgRdMachineLayers : byte
{
    Base,
    Link,
    Overlay,
}
