using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Farm;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/food/snacks/egg: cracks into an open container, squashes when thrown,
///     makes dough with flour, and a fertile one lying on the floor grows and hatches.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgEggComponent : Component
{
    /// <summary>vg13 amount_grown: hatches at 100.</summary>
    [DataField]
    public int AmountGrown;

    /// <summary>
    ///     vg13 processing_objects: a fertile egg grows while it lies on a turf. Picked up or put away, it stops for
    ///     good (vg13 drops it from processing). An egg incubator grows any egg.
    /// </summary>
    [DataField]
    public bool Fertile;

    [DataField]
    public EntProtoId HatchType = "VgMobChick";

    [DataField]
    public EntProtoId Shell = "VgTrashEgg";

    [DataField]
    public EntProtoId Smudge = "VgEggSmudge";

    [DataField]
    public EntProtoId Dough = "VgFoodDough";

    [DataField]
    public SoundSpecifier CrackSound = new SoundPathSpecifier("/Audio/_VG/Items/egg_cracking.ogg");

    [DataField]
    public SoundSpecifier SquashSound = new SoundPathSpecifier("/Audio/_VG/Items/egg_squash.ogg");
}

/// <summary>vg13 /mob/living/simple_animal/chick: grows into a chicken while no player controls it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgChickComponent : Component
{
    [DataField]
    public int AmountGrown;

    [DataField]
    public EntProtoId GrowsInto = "VgMobChicken";
}

/// <summary>vg13 /mob/living/simple_animal/chicken: fed wheat, it lays eggs, now and then a fertile one.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgChickenComponent : Component
{
    /// <summary>vg13 eggsleft: rand(1,4) a wheat, fed only below 8.</summary>
    [DataField]
    public int EggsLeft;

    [DataField]
    public int MaxEggs = 8;

    /// <summary>vg13 Life(): prob(3) to lay while it has eggs left.</summary>
    [DataField]
    public float LayChance = 0.03f;

    /// <summary>vg13: prob(10) that a laid egg is fertile, while there are fewer than ANIMAL_CHILD_CAP chickens.</summary>
    [DataField]
    public float FertileChance = 0.1f;

    [DataField]
    public EntProtoId Egg = "VgFoodEgg";

    /// <summary>What it eats: vg13 /obj/item/weapon/reagent_containers/food/snacks/grown/wheat.</summary>
    [DataField]
    public EntProtoId Feed = "VgProduceWheat";

    /// <summary>vg13 body_color: brown, black or white, picked at spawn when empty.</summary>
    [DataField, AutoNetworkedField]
    public string? Color;

    [DataField]
    public List<string> Colors = new() { "brown", "black", "white" };

    /// <summary>vg13 New(): prob(5) to be a white "Pomf chicken".</summary>
    [DataField]
    public float PomfChance = 0.05f;
}

/// <summary>vg13 /obj/machinery/egg_incubator: grows the eggs in it while powered, dinging when one hatches.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgEggIncubatorComponent : Component
{
    [DataField]
    public string Container = "vg_incubator";

    /// <summary>vg13 limit: the matter bin's rating.</summary>
    [DataField]
    public int Limit = 1;

    /// <summary>vg13 speed_bonus: round(capacitor ratings above 1 / 2).</summary>
    [DataField]
    public int SpeedBonus;

    [DataField]
    public SoundSpecifier DingSound = new SoundPathSpecifier("/Audio/_VG/Machines/ding.ogg");
}

[Serializable, NetSerializable]
public enum VgEggIncubatorVisuals : byte
{
    Active,
}

/// <summary>vg13 ANIMAL_CHILD_CAP.</summary>
public static class VgFarm
{
    public const int AnimalChildCap = 50;
}

[Serializable, NetSerializable]
public enum VgChickenVisuals : byte
{
    Color,
}
