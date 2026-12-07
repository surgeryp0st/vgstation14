using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/item/sushimat (code/modules/trader/crates/zincsaucier.dm): boiled rice goes in its bowl, three batches
///     a bowl, and a sushi ingredient used on it is rolled with a batch of that rice into its sushi, with no microwave.
/// </summary>
[RegisterComponent]
public sealed partial class VgSushiMatComponent : Component
{
    /// <summary>Batches of rice in the bowl; below zero, it never runs out (vg13's bottomless mat).</summary>
    [DataField]
    public int Rice;

    /// <summary>vg13 FLICKFRAMES: how long a roll takes, and how long until the next.</summary>
    [DataField]
    public TimeSpan RollTime = TimeSpan.FromSeconds(1.1);

    [DataField]
    public SoundSpecifier RollSound = new SoundPathSpecifier("/Audio/_VG/Effects/bamboo_rattle.ogg");

    public TimeSpan NextRoll;
}

[Serializable, NetSerializable]
public enum VgSushiMatVisuals : byte
{
    /// <summary>0 empty, 1 almost empty, 2 full.</summary>
    Rice,
}
