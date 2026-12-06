using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/space_heater/campfire (spaceheater.dm) and its stove and fireplace: wood burning in a "cell"
///     of 1000 (250 a plank), lit by anything hot while there's oxygen, heating the air and the people near it like a
///     space heater, and a cooktop for a frying pan while lit (the campfire only). See <see cref="VgCampfireSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgCampfireComponent : Component
{
    /// <summary>vg13 cell.charge: the wood left, 250 a plank.</summary>
    [DataField]
    public float Fuel = 1000;

    [DataField]
    public float MaxFuel = 1000;

    [DataField]
    public bool Lit;

    /// <summary>
    ///     vg13 nocell == 1: a campfire (wood can be recovered and it can be scattered; it burns out into a burnt
    ///     campfire). Otherwise a stove or fireplace (nocell == 2), which just dies down.
    /// </summary>
    [DataField]
    public bool Campfire = true;

    /// <summary>vg13 Crossed(): walking into it while lit sets carbon mobs alight.</summary>
    [DataField]
    public bool IgnitesCrossers = true;

    /// <summary>vg13 fireplace: its own fire, glow and stocking overlays.</summary>
    [DataField]
    public bool Fireplace;

    /// <summary>vg13 base_state.</summary>
    [DataField]
    public string BaseState = "campfire";

    /// <summary>vg13 set_temperature, in C: 15 + 5 × the fire's intensity while lit.</summary>
    [DataField]
    public float SetTemperature = 35;

    [DataField]
    public float HeatingPower = 40000;

    [DataField]
    public float IntakeRate = 0.25f;

    /// <summary>vg13 light_range_on / light_power_on.</summary>
    [DataField]
    public float LightRange = 2;

    [DataField]
    public float LightPower = 1.5f;

    /// <summary>vg13 lastcharge: the icon follows the fuel in steps of 10.</summary>
    [ViewVariables]
    public int LastCharge = -1;

    [ViewVariables]
    public TimeSpan NextTick;

    /// <summary>vg13 putOutFire(): what's left of a campfire that burned out.</summary>
    [DataField]
    public EntProtoId Burnt = "VgCampfireBurnt";

    /// <summary>vg13 campfire_embers / stove_embers, fading over 30 s.</summary>
    [DataField]
    public EntProtoId? Embers = "VgCampfireEmbers";

    [DataField]
    public SoundSpecifier FireSound = new SoundCollectionSpecifier("VgComfyFire");

    /// <summary>vg13 fireplace: the shoes hung as a stocking.</summary>
    [DataField]
    public string StockingContainer = "vg_stocking";
}

/// <summary>vg13 /obj/effect/decal/cleanable/campfire: wood used on it builds a campfire again.</summary>
[RegisterComponent]
public sealed partial class VgCampfireBurntComponent : Component
{
    [DataField]
    public EntProtoId Campfire = "VgCampfire";
}

/// <summary>vg13 /obj/item/cosmic_grill: a cooktop that cooks only while floating in space.</summary>
[RegisterComponent]
public sealed partial class VgCosmicGrillComponent : Component;

/// <summary>vg13 /obj/machinery/cooking/grill/spit: a crowbar takes it apart (the cooking is VgCookingMachine's).</summary>
[RegisterComponent]
public sealed partial class VgSpitComponent : Component;
