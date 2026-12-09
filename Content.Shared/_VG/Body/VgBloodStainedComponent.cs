using Robust.Shared.GameStates;

namespace Content.Shared._VG.Body;

/// <summary>
///     vg13's blood_DNA / add_blood(): this item is blood-stained, or on a mob, its bare hands are (bloody_hands).
///     Shown on examine ("a blood-stained jumpsuit!", "blood-stained hands!"). Set by the server's hit code; washing
///     takes it off.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgBloodStainedComponent : Component
{
    /// <summary>
    ///     The blood's colour, which the stain is shown in.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#A10808");

    /// <summary>
    ///     vg13 blood_DNA "wet paint": it's paint, which acetone takes off.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Paint;
}
