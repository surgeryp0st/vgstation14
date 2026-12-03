using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Chemistry.Tools;

/// <summary>
///     vg13 <c>/obj/item/weapon/thermometer</c>: reads a container's temperature, or a person's by the mouth.
/// </summary>
[RegisterComponent]
public sealed partial class VgThermometerComponent : Component
{
    /// <summary>The electronic one: exact, in C and K, and it doesn't break.</summary>
    [DataField]
    public bool Electronic;

    /// <summary>What a glass one becomes when smashed over a head; its mercury (or blood) splashes them.</summary>
    [DataField]
    public EntProtoId? Broken = "VgBrokenThermometer";

    [DataField]
    public SoundSpecifier BreakSound = new SoundCollectionSpecifier("GlassBreak");

    [DataField]
    public float? LastTemperature;

    [DataField]
    public string? LastReading;
}
