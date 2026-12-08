using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/food/snacks/pie throw_impact(): thrown, it splats in the face of the
///     mob it hits (blinding them and leaving cream on their face), and wherever it comes down it's a smudge and a tin.
/// </summary>
[RegisterComponent]
public sealed partial class VgPieComponent : Component
{
    [DataField] public EntProtoId Smudge = "VgPieSmudge";

    [DataField] public SoundSpecifier SplatSound = new SoundCollectionSpecifier("VgPieSplat");

    /// <summary>vg13 explosive_pie: goes off in the face it hits, or where it lands.</summary>
    [DataField] public bool Explosive;
}

/// <summary>
///     vg13 messiness.dmi "pied" on a mob hit by a pie, and the cream over their view: the first look for 5.5 seconds,
///     the second ("pied-2") for 12 more.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgPiedComponent : Component
{
    public static readonly TimeSpan FirstStage = TimeSpan.FromSeconds(5.5);
    public static readonly TimeSpan Total = TimeSpan.FromSeconds(17.5);

    /// <summary>vg13's race_prefix: "vox", "grey", "insect" or nothing.</summary>
    [DataField, AutoNetworkedField] public string Prefix = "";

    [DataField, AutoNetworkedField] public TimeSpan Start;
}
