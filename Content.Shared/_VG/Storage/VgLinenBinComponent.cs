using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Storage;

/// <summary>
///     vg13 /obj/structure/bedsheetbin (bedsheet_bin.dm): twenty white bedsheets to take one at a time. Sheets put back go
///     in on top and come out first; one small thing can be hidden among the sheets, and falls out of the next one
///     taken.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgLinenBinComponent : Component
{
    /// <summary>vg13 amount: sheets in the bin, new or put back.</summary>
    [DataField]
    public int Amount = 20;

    /// <summary>vg13 initial(amount): at half or less it shows half full.</summary>
    [DataField]
    public int Full = 20;

    [DataField]
    public EntProtoId Sheet = "BedsheetWhite";

    /// <summary>Container for the sheets put back in (vg13 sheets).</summary>
    [DataField]
    public string SheetsContainer = "vg_linen_sheets";

    /// <summary>Container for what's hidden among them (vg13 hidden).</summary>
    [DataField]
    public string HiddenContainer = "vg_linen_hidden";
}

[Serializable, NetSerializable]
public enum VgLinenBinVisuals : byte
{
    /// <summary>linenbin-full, linenbin-half or linenbin-empty.</summary>
    State,
}
