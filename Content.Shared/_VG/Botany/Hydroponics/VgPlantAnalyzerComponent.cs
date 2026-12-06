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

    [ViewVariables]
    public TimeSpan LastPrint;

    [DataField]
    public TimeSpan PrintDelay = TimeSpan.FromSeconds(4);
}

/// <summary>vg13 browse(): the analyzer's report popup for one player. A scan's popup has the print and clear links.</summary>
[Serializable, NetSerializable]
public sealed class VgPlantAnalyzerPageEvent(NetEntity analyzer, string html, bool links) : EntityEventArgs
{
    public readonly NetEntity Analyzer = analyzer;
    public readonly string Html = html;
    public readonly bool Links = links;
}

/// <summary>vg13 Topic(): the popup's print report (Clear false) or clear link.</summary>
[Serializable, NetSerializable]
public sealed class VgPlantAnalyzerLinkEvent(NetEntity analyzer, bool clear) : EntityEventArgs
{
    public readonly NetEntity Analyzer = analyzer;
    public readonly bool Clear = clear;
}
