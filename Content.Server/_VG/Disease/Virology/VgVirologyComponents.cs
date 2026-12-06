namespace Content.Server._VG.Disease.Virology;

/// <summary>
///     vg13 /obj/item/weapon/virusdish: a petri dish growing one pathogen. Its lid is SS14's Openable; it holds a 10u
///     growth medium (virus food grows it, water shrinks it, the rest feeds its mutations).
/// </summary>
[RegisterComponent, Access(typeof(VgVirologySystem))]
public sealed partial class VgVirusDishComponent : Component
{
    [ViewVariables]
    public VgDisease? Disease;

    /// <summary>
    ///     0-100; the analyser needs it high enough.
    /// </summary>
    [DataField]
    public float Growth;

    /// <summary>
    ///     vg13 info: the analysis sticker.
    /// </summary>
    [DataField]
    public string Info = string.Empty;

    [DataField]
    public bool Analysed;

    /// <summary>
    ///     vg13 /obj/item/weapon/virusdish/random: a random weighted strain at map init.
    /// </summary>
    [DataField]
    public bool RandomDisease;

    [DataField]
    public string Solution = "dish";

    [ViewVariables]
    public EntityUid? LastOpener;

    /// <summary>
    ///     vg13 cloud_delay: an open dish of an airborne pathogen breathes out a cloud this often.
    /// </summary>
    [DataField]
    public TimeSpan CloudDelay = TimeSpan.FromSeconds(8);

    [ViewVariables]
    public TimeSpan NextCloud;
}

/// <summary>
///     vg13 /obj/machinery/disease2/incubator: three dish slots that grow and mutate their pathogens while it's on.
/// </summary>
[RegisterComponent, Access(typeof(VgVirologySystem))]
public sealed partial class VgIncubatorComponent : Component
{
    public const int SlotCount = 3;

    [ViewVariables]
    public bool On;

    /// <summary>
    ///     vg13 mutatechance: 5 times the scanning modules' tiers above basic (at least once).
    /// </summary>
    [DataField]
    public float MutateChance = 5;

    /// <summary>
    ///     vg13 growthrate: 4 plus the micro-lasers' tiers above basic.
    /// </summary>
    [DataField]
    public float GrowthRate = 4;

    /// <summary>
    ///     vg13 can_focus: micro-lasers 4 tiers above basic between them.
    /// </summary>
    [DataField]
    public bool CanFocus;

    [ViewVariables]
    public int Focus;

    [ViewVariables]
    public VgIncubatorSlot?[] Slots = new VgIncubatorSlot?[SlotCount];

    [ViewVariables]
    public TimeSpan NextProcess;
}

/// <summary>
///     vg13 /dish_incubator_dish.
/// </summary>
public sealed class VgIncubatorSlot(EntityUid dish)
{
    public EntityUid Dish = dish;
    public int Major;
    public float Strength;
    public float Robustness;
    public float Effects;

    // vg13 updates/updates_new: which lights have already blinked their first time.
    public bool GrownSeen;
    public bool DrySeen;
    public bool MajorNew;
    public bool MajorSeen;
    public bool MinorNew;
    public bool MinorSeen;
}

/// <summary>
///     vg13 /obj/machinery/disease2/centrifuge: four vials spun to isolate a pathogen onto a dish or antibodies into a
///     vaccine. Unbalanced loads spin slower.
/// </summary>
[RegisterComponent, Access(typeof(VgVirologySystem))]
public sealed partial class VgIsolationCentrifugeComponent : Component
{
    public const int SlotCount = 4;

    [ViewVariables]
    public bool On;

    /// <summary>
    ///     vg13 base_efficiency: 1 + 0.3 per manipulator tier above basic.
    /// </summary>
    [DataField]
    public float BaseEfficiency = 1;

    [ViewVariables]
    public float Efficiency = 1;

    [ViewVariables]
    public float Imbalance;

    /// <summary>
    ///     vg13 special: the light that blinks when a task finishes.
    /// </summary>
    [ViewVariables]
    public int Special;

    [ViewVariables]
    public VgCentrifugeVial?[] Vials = new VgCentrifugeVial?[SlotCount];

    [ViewVariables]
    public TimeSpan NextProcess;
}

/// <summary>
///     vg13 /isolation_centrifuge_vial and its /isolation_centrifuge_task.
/// </summary>
public sealed class VgCentrifugeVial(EntityUid vial)
{
    public EntityUid Vial = vial;

    /// <summary>
    ///     Isolating to a dish (true), synthesizing a vaccine (false), or idle.
    /// </summary>
    public bool? TaskDish;

    public string Target = string.Empty;
    public string TargetName = string.Empty;
    public float Progress;
    public VgDisease? Disease;
    public int PathogenCount;
    public float AntibodyDensity;
}

/// <summary>
///     vg13 /obj/machinery/disease2/diseaseanalyser: analyses an open dish grown enough, adding its strain to the
///     database and sticking the sheet on it.
/// </summary>
[RegisterComponent, Access(typeof(VgVirologySystem))]
public sealed partial class VgDiseaseAnalyserComponent : Component
{
    /// <summary>
    ///     vg13 minimum_growth: 100, minus 6 per scanning module tier above basic.
    /// </summary>
    [DataField]
    public float MinimumGrowth = 100;

    [ViewVariables]
    public EntityUid? Dish;

    [ViewVariables]
    public EntityUid? Scanner;

    [ViewVariables]
    public string LastScanName = string.Empty;

    [ViewVariables]
    public string LastScanInfo = string.Empty;
}

/// <summary>
///     vg13 /obj/item/device/antibody_scanner.
/// </summary>
[RegisterComponent]
public sealed partial class VgImmunityScannerComponent : Component;

/// <summary>
///     vg13 /obj/effect/decal/cleanable/virusdish: a shattered dish, still carrying its pathogen.
/// </summary>
[RegisterComponent]
public sealed partial class VgBrokenDishComponent : Component;

/// <summary>
///     vg13 /obj/machinery/computer/diseasesplicer: extracts a symptom's gene from an analysed dish into its buffer,
///     splices the buffer into a dish, or burns it to a GNA disk.
/// </summary>
[RegisterComponent, Access(typeof(VgVirologySystem))]
public sealed partial class VgDiseaseSplicerComponent : Component
{
    /// <summary>
    ///     vg13 DISEASE_SPLICER_*_TICKS: 5 process ticks.
    /// </summary>
    public const int Ticks = 5;

    [ViewVariables]
    public VgDiseaseEffect? Memory;

    /// <summary>
    ///     Whether the buffered gene came from an analysed dish, so it's known by name.
    /// </summary>
    [ViewVariables]
    public bool Analysed;

    [ViewVariables]
    public EntityUid? Dish;

    [ViewVariables]
    public int Burning;

    [ViewVariables]
    public int Splicing;

    [ViewVariables]
    public int Scanning;

    /// <summary>
    ///     A gene went into the current dish: on ejection it becomes a new strain.
    /// </summary>
    [ViewVariables]
    public bool Spliced;

    [ViewVariables]
    public TimeSpan NextProcess;
}

/// <summary>
///     vg13 /obj/item/weapon/disk/disease: a GNA disk holding one symptom's gene.
/// </summary>
[RegisterComponent, Access(typeof(VgVirologySystem))]
public sealed partial class VgGnaDiskComponent : Component
{
    [ViewVariables]
    public VgDiseaseEffect? Effect;
}
