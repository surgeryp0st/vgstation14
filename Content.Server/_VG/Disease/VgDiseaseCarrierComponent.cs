namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 mob virus2 and immune_system: the pathogens a mob carries and the antibodies it fights them with.
///     Diseases are server-side, as SS14's bloodstream is.
/// </summary>
[RegisterComponent, Access(typeof(VgDiseaseSystem))]
public sealed partial class VgDiseaseCarrierComponent : Component
{
    /// <summary>
    ///     vg13 virus2, keyed by "uniqueID-subID".
    /// </summary>
    [ViewVariables]
    public Dictionary<string, VgDisease> Diseases = new();

    /// <summary>
    ///     vg13 immune_system.strength: antibody concentrations are multiplied by it. An overload drops it to 0.
    /// </summary>
    [DataField]
    public float ImmuneStrength = 1;

    /// <summary>
    ///     vg13 immune_system.overloaded: after an overload nothing is kept out and antibodies stop growing.
    /// </summary>
    [ViewVariables]
    public bool Overloaded;

    /// <summary>
    ///     vg13 immune_system.antibodies: concentration (0-100) per antigen, rolled at birth.
    /// </summary>
    [ViewVariables]
    public Dictionary<string, float> Antibodies = new();

    /// <summary>
    ///     vg13 mob size, which scales fever: 0.2 tiny, 0.5 small, 1 normal, 1.5 big, 2 huge.
    /// </summary>
    [DataField]
    public float FeverScale = 1;
}
