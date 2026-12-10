using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Robotics;

/// <summary>
///     vg13 /obj/mecha (code/modules/mecha/mecha.dm): an exosuit, driven by the mob in its pilot seat (SS14's
///     <c>ContainerVehicle</c>). It steps a tile every <see cref="StepIn"/> deciseconds, turning costs a step, and every
///     step draws <see cref="StepEnergyDrain"/> from its cell. Health, damage absorption and deflection are vg13's;
///     at no health it leaves its wreckage. Movement and combat are the server's (<c>VgMechSystem</c>).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgMechComponent : Component
{
    /// <summary>vg13 step_in: deciseconds between steps.</summary>
    [DataField, AutoNetworkedField]
    public float StepIn = 10;

    /// <summary>vg13 step_energy_drain: cell units (0.72 J each) a step or a turn uses.</summary>
    [DataField]
    public float StepEnergyDrain = 10;

    /// <summary>vg13 health: the damage it takes before it's wrecked.</summary>
    [DataField, AutoNetworkedField]
    public float MaxHealth = 300;

    /// <summary>vg13 deflect_chance: percent chance a projectile or thrown thing bounces off.</summary>
    [DataField]
    public float DeflectChance = 10;

    /// <summary>vg13 damage_absorption: brute, fire, bullet, laser, energy, bomb multipliers (missing is 1).</summary>
    [DataField]
    public Dictionary<string, float> DamageAbsorption = new()
    {
        ["brute"] = 0.8f, ["fire"] = 1.2f, ["bullet"] = 0.9f, ["laser"] = 1, ["energy"] = 1, ["bomb"] = 1,
    };

    /// <summary>vg13 max_equip: how much equipment it holds.</summary>
    [DataField]
    public int MaxEquip = 3;

    /// <summary>vg13 max_temperature, in kelvin: hotter fires damage it.</summary>
    [DataField]
    public float MaxTemperature = 25000;

    /// <summary>vg13 enter_delay, in seconds.</summary>
    [DataField]
    public float EnterDelay = 4;

    /// <summary>vg13 force: a punch does rand(force/2, force) brute.</summary>
    [DataField]
    public float Force = 10;

    /// <summary>vg13 enclosed: a closed cockpit (and a 30% chance of an explosion when it's destroyed).</summary>
    [DataField]
    public bool Enclosed = true;

    /// <summary>vg13 dir_in: the way it faces when someone gets in or out.</summary>
    [DataField]
    public Direction DirIn = Direction.South;

    /// <summary>vg13 mecha_punch_sound.</summary>
    [DataField]
    public SoundSpecifier PunchSound = new SoundPathSpecifier("/Audio/_VG/weapons/smash.ogg");

    /// <summary>vg13 wreckage: what's left when it's destroyed.</summary>
    [DataField]
    public EntProtoId? Wreckage;

    /// <summary>vg13 lock_dir: steps keep the facing.</summary>
    [DataField, AutoNetworkedField]
    public bool LockDir;

    /// <summary>vg13 delayNextAttack(MECHA_MELEE_DELAY): the next punch.</summary>
    [ViewVariables]
    public TimeSpan NextMelee;

    /// <summary>vg13 occupant_message(prevent_spam): the last repeated message.</summary>
    [ViewVariables]
    public TimeSpan LastMessage;
}

/// <summary>vg13 working exosuits' wreckage: the parts a welder may cut out of it.</summary>
[RegisterComponent]
public sealed partial class VgMechWreckageComponent : Component
{
    /// <summary>vg13 welder_salvage: plasteel, steel and rods, then up to two of these.</summary>
    [DataField]
    public List<EntProtoId> Parts = new();

    [ViewVariables]
    public List<EntProtoId>? WelderSalvage;

    [ViewVariables]
    public List<EntProtoId>? WirecuttersSalvage;

    [ViewVariables]
    public bool Rolled;
}

[Serializable, NetSerializable]
public enum VgMechVisuals : byte
{
    Occupied,
}

[Serializable, NetSerializable]
public enum VgMechVisualLayers : byte
{
    Base,
}
