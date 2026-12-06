using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Botany.Hydroponics;

/// <summary>
///     vg13 /obj/item/device/analyzer/plant_analyzer (hydro_tools.dm): scans seeds, produce and trays into a report it
///     keeps, shows in a window and prints on paper. Server-side.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgPlantAnalyzerComponent : Component
{
    /// <summary>vg13 form_title: "apple (#12)".</summary>
    [ViewVariables]
    public string? FormTitle;

    /// <summary>vg13 last_data: the last scan's HTML, what a printed report says.</summary>
    [ViewVariables]
    public string? LastData;

    /// <summary>The last scan, as the window draws it.</summary>
    [ViewVariables]
    public VgPlantScan? LastScan;

    [ViewVariables]
    public TimeSpan LastPrint;

    [DataField]
    public TimeSpan PrintDelay = TimeSpan.FromSeconds(4);
}

[Serializable, NetSerializable]
public enum VgPlantAnalyzerUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgPlantAnalyzerState(VgPlantScan? scan) : BoundUserInterfaceState
{
    public readonly VgPlantScan? Scan = scan;
}

/// <summary>What a scan saw: the plant's genes, the sample's or tray's reagents, and the tray itself.</summary>
[Serializable, NetSerializable]
public sealed class VgPlantScan
{
    /// <summary>vg13 form_title: "apple (#12)".</summary>
    public string Title = string.Empty;

    public VgSeedData Seed = new();

    /// <summary>The produce or tray's reagents; null for a seed packet.</summary>
    public List<ReagentQuantity>? Contents;

    /// <summary>vg13 lists what the plant will produce for packets and trays, not for produce.</summary>
    public bool ShowProduces;

    public VgTrayScan? Tray;
}

/// <summary>The scanned tray's state (vg13's analyzer doesn't report it; its examine text does).</summary>
[Serializable, NetSerializable]
public sealed class VgTrayScan
{
    public float Water, Nutrient, Toxin, Pest, Weed, Health, Age;
    public bool Dead, ImproperLight, ImproperKpa, ImproperHeat, Hematophage;
    public int Harvest, MissingGas;
}

[Serializable, NetSerializable]
public sealed class VgPlantAnalyzerPrintMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgPlantAnalyzerClearMessage : BoundUserInterfaceMessage;
