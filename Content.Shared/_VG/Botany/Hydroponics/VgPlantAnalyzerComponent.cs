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

    /// <summary>vg13 last_data: the last scan's HTML.</summary>
    [ViewVariables]
    public string? LastData;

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
public sealed class VgPlantAnalyzerState(string html) : BoundUserInterfaceState
{
    public readonly string Html = html;
}

[Serializable, NetSerializable]
public sealed class VgPlantAnalyzerPrintMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgPlantAnalyzerClearMessage : BoundUserInterfaceMessage;
