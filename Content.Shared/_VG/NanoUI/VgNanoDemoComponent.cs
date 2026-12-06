namespace Content.Shared._VG.NanoUI;

/// <summary>
/// A debug machine for trying NanoUI templates in game (Content.Server's VgNanoDemoSystem): shows a
/// sample data file and lets actions change it.
/// </summary>
[RegisterComponent]
public sealed partial class VgNanoDemoComponent : Component
{
    /// <summary>Sample file name, without .yml.</summary>
    [DataField]
    public string Sample = "nano_demo";

    [ViewVariables]
    public Dictionary<string, VgNanoValue>? Data;
}
