using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Botany.SeedMobs;

/// <summary>
///     vg13 /mob/living/carbon/monkey/diona: a nymph that lives on light, tends trays, samples blood and grows into a
///     Diona once it has five donors and 400 nutrition.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgDionaNymphComponent : Component
{
    /// <summary>vg13 donors: the real names it has taken blood from.</summary>
    [DataField]
    public HashSet<string> Donors = new();

    [DataField]
    public int DonorsToEvolve = 5;

    [DataField]
    public float NutritionToEvolve = 400;

    /// <summary>vg13 nutrition cap for a nymph fed by light.</summary>
    [DataField]
    public float MaxNutrition = 500;

    [DataField]
    public EntProtoId Adult = "MobDiona";
}

/// <summary>
///     vg13 /mob/living/carbon/monkey/mushroom: a walking mushroom that, played, grows (faster in the dark) into a
///     mushroom person.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgMoshrumComponent : Component
{
    /// <summary>vg13 growth: 0 to 100.</summary>
    [DataField]
    public float Growth;

    [DataField]
    public EntProtoId Adult = "MobMushroom";
}

/// <summary>vg13 fertilize_plant(): refills a nearby tray's nutrients for 25 nutrition.</summary>
public sealed partial class VgNymphFertilizeActionEvent : InstantActionEvent;

/// <summary>vg13 eat_weeds(): pulls the weeds out of a nearby tray.</summary>
public sealed partial class VgNymphEatWeedsActionEvent : InstantActionEvent;

/// <summary>vg13 evolve(): grows into a Diona.</summary>
public sealed partial class VgNymphEvolveActionEvent : InstantActionEvent;

/// <summary>vg13 steal_blood(): a blood sample from someone next to it.</summary>
public sealed partial class VgNymphStealBloodActionEvent : EntityTargetActionEvent;
