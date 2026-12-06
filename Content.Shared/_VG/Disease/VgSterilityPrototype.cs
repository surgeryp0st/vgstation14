using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Disease;

/// <summary>
///     vg13 item sterility (0-100): the percent chance a piece of clothing covering the right part stops a pathogen,
///     keyed by entity prototype ID and inherited through parents. Clothing without an entry gets vg13's defaults
///     (<see cref="VgSterility"/>).
/// </summary>
[Prototype("vgSterility")]
public sealed partial class VgSterilityPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public float Sterility;
}
