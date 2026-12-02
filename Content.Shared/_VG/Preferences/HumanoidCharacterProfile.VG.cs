using Content.Shared._VG.Preferences;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>
    ///     vg13's character options. Treat as immutable: change a clone and use <see cref="WithVg"/>.
    /// </summary>
    [DataField]
    public VgCharacterSettings Vg { get; set; } = new();

    public HumanoidCharacterProfile WithVg(VgCharacterSettings vg)
    {
        return new(this) { Vg = vg };
    }
}
