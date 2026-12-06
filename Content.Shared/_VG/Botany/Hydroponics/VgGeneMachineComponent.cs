using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Botany.Hydroponics;

public enum VgGeneMachineKind : byte
{
    /// <summary>vg13 /obj/machinery/botany/extractor, the lysis-isolation centrifuge: copies a gene group onto a disk.</summary>
    Extractor,

    /// <summary>vg13 /obj/machinery/botany/editor, the bioballistic delivery system: fires a disk's genes into a packet.</summary>
    Editor,
}

/// <summary>vg13 GENEGUN_MODE_SPLICE and GENEGUN_MODE_PURGE.</summary>
[Serializable, NetSerializable]
public enum VgGeneGunMode : byte
{
    /// <summary>Blends the gene's values into the plant's (most are averaged 40-60%, traits kept if either has them).</summary>
    Splice = 1,

    /// <summary>Replaces the plant's values with the gene's.</summary>
    Purge = 2,
}

/// <summary>
///     vg13 /obj/machinery/botany (seed_machines.dm): a machine taking one seed packet and one flora disk. The
///     centrifuge scans a packet (destroying it) into its buffer and copies a gene group from it onto a blank disk;
///     the bioballistic delivery system applies a disk's genes to a packet. Each task takes vg13's action_time.
///     Server-side; the window works from <see cref="VgGeneMachineBuiState"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgGeneMachineComponent : Component
{
    [DataField]
    public VgGeneMachineKind Kind;

    [DataField]
    public string SeedContainer = "vg_gene_seed";

    [DataField]
    public string DiskContainer = "vg_gene_disk";

    /// <summary>vg13 active: a task is running.</summary>
    [ViewVariables]
    public bool Active;

    [ViewVariables]
    public TimeSpan FinishAt;

    /// <summary>vg13 action_time: 50 deciseconds.</summary>
    [DataField]
    public TimeSpan ActionTime = TimeSpan.FromSeconds(5);

    /// <summary>vg13 time_coeff: the manipulator ratings (one tier-1 manipulator: 1).</summary>
    [DataField]
    public float TimeCoeff = 1;

    /// <summary>vg13 failed_task.</summary>
    [ViewVariables]
    public bool Failed;

    /// <summary>vg13 eject_disk: spit the disk out when the task ends.</summary>
    [ViewVariables]
    public bool EjectDisk;

    /// <summary>vg13 extractor genetics: the scanned line in the buffer.</summary>
    [ViewVariables]
    public VgSeedData? Genetics;

    [DataField]
    public VgGeneGunMode Mode = VgGeneGunMode.Splice;

    /// <summary>vg13 times_to_splice, 1 to 10.</summary>
    [DataField]
    public int TimesToSplice = 1;

    [DataField]
    public SoundSpecifier HappySound = new SoundPathSpecifier("/Audio/_VG/Machines/notify.ogg");

    [DataField]
    public SoundSpecifier UnhappySound = new SoundPathSpecifier("/Audio/Machines/buzz-two.ogg");

    [DataField]
    public SoundSpecifier EjectSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
}

/// <summary>A gene group copied off a line (vg13 /datum/plantgene): the group and the line's values at the time.</summary>
public sealed class VgPlantGeneSample
{
    public VgPlantGene Gene;
    public VgSeedData Values = new();
}

/// <summary>
///     vg13 /obj/item/weapon/disk/botany, the flora data disk: the genes copied onto it and where they came from.
///     Server-side.
/// </summary>
[RegisterComponent]
public sealed partial class VgFloraDiskComponent : Component
{
    [ViewVariables]
    public List<VgPlantGeneSample> Genes = new();

    /// <summary>vg13 genesource.</summary>
    [ViewVariables]
    public string GeneSource = "unknown";
}

[Serializable, NetSerializable]
public enum VgGeneMachineUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgGeneMachineBuiState : BoundUserInterfaceState
{
    public VgGeneMachineKind Kind;
    public bool Active;

    /// <summary>The loaded packet's name, or null.</summary>
    public string? Loaded;

    public bool Disk;

    /// <summary>Centrifuge: the buffer's line. Delivery system: the disk's gene source.</summary>
    public string? SourceName;

    /// <summary>Delivery system: the disk's gene groups, comma-separated.</summary>
    public string? Locus;

    public VgGeneGunMode Mode;
    public int TimesToSplice;
}

[Serializable, NetSerializable]
public sealed class VgGeneMachineEjectPacketMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgGeneMachineEjectDiskMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgGeneMachineScanMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgGeneMachineGetGeneMessage(VgPlantGene gene) : BoundUserInterfaceMessage
{
    public readonly VgPlantGene Gene = gene;
}

[Serializable, NetSerializable]
public sealed class VgGeneMachineClearBufferMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgGeneMachineApplyMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgGeneMachineToggleModeMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgGeneMachineSpliceAmountMessage(int amount) : BoundUserInterfaceMessage
{
    public readonly int Amount = amount;
}
