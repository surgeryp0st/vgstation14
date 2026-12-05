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

    /// <summary>vg13 /datum/butchering_product/feathers/chicken amount: plucked one at a time with a grab-intent hand.</summary>
    [DataField]
    public int Feathers = 3;

    [DataField]
    public int MaxFeathers = 3;

    /// <summary>vg13 feather_regen: a second a Life() tick while it has 2 feathers or fewer.</summary>
    [DataField]
    public TimeSpan FeatherRegen;

    /// <summary>vg13: feathers grow back after 5 minutes.</summary>
    [DataField]
    public TimeSpan RegrowTime = TimeSpan.FromMinutes(5);

    /// <summary>vg13 feather_colors by body_color: the feather stack plucked from it.</summary>
    [DataField]
    public Dictionary<string, EntProtoId> FeatherProtos = new()
    {
        { "brown", "VgFeatherBrown1" },
        { "white", "VgFeatherWhite1" },
        { "black", "VgFeatherBlack1" },
    };
}

/// <summary>
///     Raised on a mob clicked by an empty hand on grab intent, before vg13's grab: handled, it doesn't grab (vg13
///     attack_hand() overrides such as plucking a chicken).
/// </summary>
[ByRefEvent]
public record struct VgGrabIntentHandEvent(EntityUid User, bool Handled = false);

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

    /// <summary>
    ///     vg13 box_cloner: what it takes in place of eggs (input_path), and the mob each one grows into
    ///     (handle_growth()). Null for the egg incubator, whose eggs hatch themselves.
    /// </summary>
    [DataField]
    public EntProtoId? Input;

    [DataField]
    public EntProtoId? Spawn;

    [DataField]
    public string IdleState = "incubator_old";

    [DataField]
    public string ActiveState = "incubator_old_on";
}

/// <summary>vg13 meat/box amount_cloned: how far along a box cloner is with this.</summary>
[RegisterComponent]
public sealed partial class VgCloningProgressComponent : Component
{
    [DataField]
    public int Amount;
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
    /// <summary>vg13 chicken_plucked: the last feather is gone.</summary>
    Plucked,
}

/// <summary>vg13 egg attackby() with a crayon: icon_state "egg-[colourName]".</summary>
[Serializable, NetSerializable]
public enum VgEggVisuals : byte
{
    Color,
}

/// <summary>
///     vg13 /mob/living/simple_animal/hostile/retaliate/box: a pig descendant that fattens from a baby (size 2) to a
///     prize-winning porker (size 4), rand(0, 2) fat every Life() tick and a size every 200; butchered, it gives a box
///     meat per size.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgBoxComponent : Component
{
    [DataField]
    public int Size = 2;

    [DataField]
    public int MaxSize = 4;

    [DataField]
    public int Fat;

    /// <summary>vg13 BOX_GROWTH_BAR.</summary>
    [DataField]
    public int GrowthBar = 200;

    [DataField]
    public EntProtoId Meat = "VgFoodMeatBox";
}

[Serializable, NetSerializable]
public enum VgBoxVisuals : byte
{
    Size,
    Dead,
}

