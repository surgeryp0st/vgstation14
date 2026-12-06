using Robust.Shared.Audio;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13 /obj/item/device/healthanalyzer: use it on someone to read their vitals into chat, use it in hand to read the
///     last scan again.
/// </summary>
[RegisterComponent]
public sealed partial class VgHealthAnalyzerComponent : Component
{
    /// <summary>
    ///     vg13 mode: whether the readout lists damage limb by limb ("Switch mode").
    /// </summary>
    [DataField]
    public bool Mode = true;

    /// <summary>
    ///     vg13 last_reading: the last scan's text, as chat markup. Server only.
    /// </summary>
    [ViewVariables]
    public string? LastReading;

    /// <summary>
    ///     vg13 last_scantime: scans within a second of the last one are silent.
    /// </summary>
    [ViewVariables]
    public TimeSpan LastScan;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_VG/Items/healthanalyzer.ogg");
}
