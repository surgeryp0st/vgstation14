using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 food_flags: what a snack is made of, for diets (vegetarians, vegans, the lactose intolerant, skeletons) and dipping.
/// </summary>
[Flags]
public enum VgFoodFlags
{
    None = 0,
    Meat = 1 << 0,
    Animal = 1 << 1,
    Sweet = 1 << 2,
    Liquid = 1 << 3,
    SkeletonFriendly = 1 << 4,
    Lactose = 1 << 5,
    Dippable = 1 << 6,
}

/// <summary>
///     A vg13 snack (/obj/item/weapon/reagent_containers/food/snacks): its food_flags and filling_color.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgFoodComponent : Component
{
    [DataField, AutoNetworkedField]
    public VgFoodFlags Flags;

    /// <summary>vg13 filling_color: the colour this food gives a custom dish it's put into, or a plate it leaves.</summary>
    [DataField, AutoNetworkedField]
    public Color FillingColor = Color.White;

    /// <summary>vg13 bitesize when it's worked out at runtime (grown produce: 1 + volume / 2); overrides the Edible's.</summary>
    [DataField, AutoNetworkedField]
    public float? BiteSize;
}

/// <summary>
///     vg13 slice_path/slices_num: cut on a table or tray with a sharp item into <see cref="Count"/> slices that share the
///     whole thing's reagents. A blade under vg13's kitchen-knife sharpness (1.2) loses a slice or more.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgSliceableComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Slice;

    [DataField]
    public int Count = 1;
}

/// <summary>
///     vg13 sharpness and sharpness_flags on an item: how well it cuts (a kitchen knife is 1.2), for slicing food and
///     surgery. Items without it fall back on their melee damage's vg13 sharpness.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgSharpComponent : Component
{
    [DataField]
    public float Sharpness = 1f;
}

/// <summary>
///     vg13 /obj/item/weapon/tray: a serving tray. Food on one can be sliced off a table. Items put on it ride on it
///     (parented to it where they were put down, as vg13's vis_contents), up to <see cref="MaxCarry"/> (tiny items
///     weigh 1, small 3, normal 5); dropping it anywhere but a table, throwing it, hitting someone with it or breaking it
///     sends them flying.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgServingTrayComponent : Component
{
    [DataField]
    public int MaxCarry = 10;

    /// <summary>When a drop is checked for a table under it (vg13 dropped() looks after a spawn()).</summary>
    [ViewVariables]
    public TimeSpan? CheckDrop;

    /// <summary>vg13 cooldown: the rolling-pin shield bash, once every 2.5 s.</summary>
    [ViewVariables]
    public TimeSpan NextBash;
}

/// <summary>
///     vg13 snacks/multispawner: comes out of the microwave as pieces of <see cref="Child"/>, its reagents shared out
///     <see cref="ChildVolume"/> units or less each (sliders, sushi).
/// </summary>
[RegisterComponent]
public sealed partial class VgMultispawnerComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Child;

    [DataField]
    public float ChildVolume = 3;
}

/// <summary>vg13 dough attackby(): a rolling pin flattens it into <see cref="Result"/>, if it's lying on something.</summary>
[RegisterComponent]
public sealed partial class VgRollableComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Result;
}

/// <summary>vg13 meat poisonsacs: the gland a food processor takes out, along with the toxins.</summary>
[RegisterComponent]
public sealed partial class VgPoisonSacsComponent : Component
{
    [DataField(required: true)]
    public Robust.Shared.Prototypes.EntProtoId Gland;
}
