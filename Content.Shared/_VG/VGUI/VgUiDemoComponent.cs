namespace Content.Shared._VG.VGUI;

/// <summary>
/// A debug machine for trying VGUI templates in game (Content.Server's VgUiDemoSystem): shows a
/// sample data file and lets actions change it.
/// </summary>
[RegisterComponent]
public sealed partial class VgUiDemoComponent : Component
{
    /// <summary>Sample file name, without .yml.</summary>
    [DataField]
    public string Sample = "vgui_demo";

    [ViewVariables]
    public Dictionary<string, VgUiValue>? Data;
}
