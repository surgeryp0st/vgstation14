using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/item/weapon/kitchen/utensil (kitchen.dm) spoons, sporks and forks: clicking food loads a bite onto it
///     (load_food()), which is then eaten by clicking yourself or using it in hand, or fed to someone else after a
///     moment (feed_to()). What it can load from is the food's SS14 utensil type (vg13 valid_utensils). See
///     <see cref="VgUtensilSystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgUtensilComponent : Component
{
    [DataField]
    public string Solution = "utensil";

    /// <summary>vg13 "a spoonful of", "a forkful of", "a sporkful of": the Fluent key of the noun.</summary>
    [DataField]
    public LocId Mouthful = "vg-utensil-forkful";

    /// <summary>vg13 loaded_food: the name of what's on it, or null when it's empty.</summary>
    [DataField, AutoNetworkedField]
    public string? Loaded;

    /// <summary>vg13 food_type, for its look on the utensil.</summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? LoadedProto;

    /// <summary>vg13 FOOD_LIQUID (the eating sound), and a spork's liquid_content (a spoon's fillings, not a forkful).</summary>
    [DataField, AutoNetworkedField]
    public bool Liquid;

    /// <summary>vg13 food_overlay.color: the food's filling colour, for a spoonful.</summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>vg13 do_mob(): how long feeding someone else takes.</summary>
    [DataField]
    public TimeSpan FeedTime = TimeSpan.FromSeconds(3);

    /// <summary>
    ///     vg13 fork and spork attack(): with nothing on it, aimed at the eyes or head (or yourself), it stabs an eye
    ///     (eyestab()) on any intent.
    /// </summary>
    [DataField]
    public bool Eyestab;
}

[Serializable, NetSerializable]
public sealed partial class VgUtensilFeedDoAfterEvent : SimpleDoAfterEvent;
