using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/pan (pan.dm), the frying pan: an open 100 unit container that also holds
///     up to 10 ingredients. On a cooktop (<see cref="VgCooktopComponent"/>) it heats what's in it and, after the recipe's
///     time (10 s without one), makes the pan recipe they add up to, or burns them into a mess; left on, the result
///     burns too. It dumps out on floors, mobs and (on disarm intent) tables, hits like a club and is worn as a helmet,
///     pouring itself over the wearer. Server-side; the client draws the filling and the ingredients.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgPanComponent : Component
{
    [DataField]
    public string Container = "vg_pan";

    [DataField]
    public string Solution = "pan";

    /// <summary>vg13 limit: ingredients it holds at once.</summary>
    [DataField]
    public int Limit = 10;

    /// <summary>vg13 speed_multiplier.</summary>
    [DataField]
    public float SpeedMultiplier = 1;

    /// <summary>vg13 cookingprogress, in seconds.</summary>
    [DataField]
    public float Progress;

    /// <summary>vg13 burned: the dish already burned, so the mess isn't burned again.</summary>
    [DataField]
    public bool Burned;

    /// <summary>vg13 currentrecipe.</summary>
    [DataField]
    public ProtoId<VgRecipePrototype>? Recipe;

    /// <summary>vg13 chef: who last added something or picked it up.</summary>
    [DataField]
    public EntityUid? Chef;

    /// <summary>The cooktop it's cooking on (vg13 fast_objects).</summary>
    [DataField]
    public EntityUid? Cooktop;

    [DataField]
    public TimeSpan NextTick;

    /// <summary>What the reagents were last time, so heating them doesn't count as a change.</summary>
    [ViewVariables]
    public string? ReagentKey;

    /// <summary>The ingredients, for the client to draw at half size.</summary>
    [DataField, AutoNetworkedField]
    public List<EntProtoId> Shown = new();

    /// <summary>The reagent filling: pan20 … pan100, or none.</summary>
    [DataField, AutoNetworkedField]
    public string? Fill;

    [DataField, AutoNetworkedField]
    public Color FillColor = Color.White;
}

/// <summary>
///     vg13 is_cooktop (the cooktop component): a frying pan used on it goes on top and cooks (<see cref="VgPanComponent"/>);
///     a hand takes it back. Server-side.
/// </summary>
[RegisterComponent]
public sealed partial class VgCooktopComponent : Component
{
    /// <summary>vg13 render_cookvessel(): where the pan sits, in pixels.</summary>
    [DataField]
    public Vector2 Offset = new(0, 5);

    /// <summary>vg13 cook_temperature(): COOKTEMP_DEFAULT, 316 C.</summary>
    [DataField]
    public float Temperature = 589.15f;

    /// <summary>vg13 cook_energy(): joules a pan tick (0.5 s). Cooking machines: active power × 0.5 s × 90%.</summary>
    [DataField]
    public float Energy = 500;

    /// <summary>vg13 can_cook(): a machine needs power.</summary>
    [DataField]
    public bool NeedsPower;

    [DataField]
    public EntityUid? Vessel;
}
