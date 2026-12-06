using Content.Shared._VG.Botany.Bees;
using Content.Shared._VG.Botany.Hydroponics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Botany.Bees;

/// <summary>
///     vg13 /datum/bee (bees_datums.dm): one bug. Bugs aren't entities; a swarm entity carries them, a hive counts the
///     ones inside and remembers the ones out, and a bug net holds them.
/// </summary>
public sealed class VgBee
{
    public ProtoId<VgBeeSpeciesPrototype> Species = VgBeeSystem.NormalBees;
    public bool Queen;
    public EntityUid? Home;
    public EntityUid? Swarm;

    /// <summary>Brute a sting does, and extra toxicity; taken from the hive when it leaves.</summary>
    public float Damage = 1;

    public float Toxic;
    public float Health = 10;
    public float MaxHealth = 10;
    public List<VgSeedData> Pollens = new();
    public VgBeeIntent Intent = VgBeeIntent.Roaming;
    public int Fatigue;
    public int Bored;
    public int Exhaustion;
    public float Toxins;
    public bool Wild;

    // Queens.
    public bool Colonizing;
    public int Searching;

    public static VgBee Make(ProtoId<VgBeeSpeciesPrototype> species, bool queen, EntityUid? home = null,
        VgApiaryComponent? hive = null)
    {
        var bee = new VgBee { Species = species, Queen = queen, Home = home };
        if (queen)
            bee.Health = bee.MaxHealth = 15;
        if (hive != null)
        {
            bee.Damage = hive.Damage;
            bee.Toxic = hive.Toxic;
        }

        return bee;
    }
}

/// <summary>vg13 /mob/living/simple_animal/bee: a swarm of bugs moving and deciding together.</summary>
[RegisterComponent]
public sealed partial class VgBeeSwarmComponent : Component
{
    [ViewVariables]
    public List<VgBee> Bees = new();

    [ViewVariables]
    public VgBeeIntent Intent = VgBeeIntent.Roaming;

    [ViewVariables]
    public bool IntentChange;

    [ViewVariables]
    public ProtoId<VgBeeSpeciesPrototype>? Species;

    [ViewVariables]
    public EntityUid? Home;

    /// <summary>A hive the swarm's queen is taking it to.</summary>
    [ViewVariables]
    public EntityUid? Destination;

    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public EntityCoordinates? TargetTile;

    [ViewVariables]
    public EntityUid? TargetPlant;

    [ViewVariables]
    public HashSet<EntityUid> VisitedPlants = new();

    /// <summary>A tile it's building a wild hive on.</summary>
    [ViewVariables]
    public EntityCoordinates? Building;

    [ViewVariables]
    public int Calmed;

    [ViewVariables]
    public int Pollinating;

    [ViewVariables]
    public float PhysicalDamage;

    [ViewVariables]
    public float PoisonDamage;

    [ViewVariables]
    public bool Wander = true;

    [ViewVariables]
    public int TurnsSinceMove;

    /// <summary>vg13 faction "\ref[user]": a hornet keeper the swarm leaves alone.</summary>
    [ViewVariables]
    public EntityUid? Friend;

    [ViewVariables]
    public TimeSpan NextLife;

    [ViewVariables]
    public TimeSpan NextChaseStep;

    /// <summary>Bugs it starts with when spawned from a prototype (vg13's preset swarms).</summary>
    [DataField]
    public int StartBees;

    [DataField]
    public bool StartQueen;

    [DataField]
    public ProtoId<VgBeeSpeciesPrototype> StartSpecies = VgBeeSystem.NormalBees;

    [DataField]
    public float StartDamage = 1;

    [DataField]
    public float StartToxic;

    [DataField]
    public bool StartWild;

    [DataField]
    public VgBeeIntent StartIntent = VgBeeIntent.Roaming;
}

/// <summary>vg13 /obj/machinery/apiary (bees_apiary.dm).</summary>
[RegisterComponent]
public sealed partial class VgApiaryComponent : Component
{
    public const int MaxBeesPerHive = 40;

    [DataField]
    public string Solution = "apiary";

    /// <summary>vg13 apiary_icon: "apiary", or "apiary-wild" and the like for wild hives, which have no honey overlay.</summary>
    [DataField]
    public string Icon = "apiary";

    [DataField]
    public float Beezeez;

    [DataField]
    public float NutriLevel;

    [DataField]
    public float YieldMod = 1;

    [DataField]
    public float Damage = 1;

    [DataField]
    public float Toxic;

    [DataField]
    public TimeSpan CycleDelay = TimeSpan.FromSeconds(10);

    [ViewVariables]
    public TimeSpan NextCycle;

    [DataField]
    public int QueensInside;

    [DataField]
    public int WorkersInside;

    [ViewVariables]
    public HashSet<VgBee> BeesOutside = new();

    [ViewVariables]
    public List<VgSeedData> Pollen = new();

    [DataField]
    public EntProtoId? Kit = "VgApiaryKit";

    /// <summary>vg13 wild: 0 a regular apiary, 1 wild (break it to harvest), 2 dangerous (every bug that leaves is angry).</summary>
    [DataField]
    public int Wild;

    /// <summary>vg13's angry hives refill to 20 workers on their own and only send out killers.</summary>
    [DataField]
    public bool AngryProcess;

    [DataField]
    public ProtoId<VgBeeSpeciesPrototype>? Species;

    /// <summary>vg13 open_for_exile: a new hive is for homeless queens for its first 20 s.</summary>
    [ViewVariables]
    public TimeSpan OpenForExile;

    [ViewVariables]
    public EntityUid? Friend;

    /// <summary>vg13 apiary_reservation: a queen's swarm on its way to move in.</summary>
    [ViewVariables]
    public EntityUid? ReservedBy;

    [ViewVariables]
    public TimeSpan ReservedUntil;

    /// <summary>Wild hives' health; broken, they let their bugs out and drop their combs.</summary>
    [DataField]
    public float Health = 100;
}

/// <summary>vg13 /obj/structure/wild_apiary: a hive a homeless queen's swarm is building.</summary>
[RegisterComponent]
public sealed partial class VgWildApiaryBuildComponent : Component
{
    [DataField]
    public int RemainingWork = 10;

    [DataField]
    public float Health = 20;

    [DataField]
    public string Prefix = string.Empty;

    [DataField]
    public EntProtoId Hive = "VgApiaryWild";
}

/// <summary>vg13 /obj/item/weapon/bee_net.</summary>
[RegisterComponent]
public sealed partial class VgBeeNetComponent : Component
{
    public const int MaxBees = 100;

    [ViewVariables]
    public List<VgBee> Caught = new();

    [ViewVariables]
    public ProtoId<VgBeeSpeciesPrototype>? Species;
}

/// <summary>vg13 /obj/item/queen_bee: a queen to put in an apiary.</summary>
[RegisterComponent]
public sealed partial class VgQueenBeePacketComponent : Component
{
    [DataField]
    public ProtoId<VgBeeSpeciesPrototype> Species = VgBeeSystem.NormalBees;

    /// <summary>vg13 hornet queens remember whoever put them in and teach their spawn not to attack them.</summary>
    [DataField]
    public bool BefriendUser;
}

/// <summary>vg13 /obj/item/apiary: built into an apiary on an empty floor next to you.</summary>
[RegisterComponent]
public sealed partial class VgApiaryKitComponent : Component
{
    [DataField]
    public EntProtoId Build = "VgApiary";

    [ViewVariables]
    public EntityCoordinates? Target;
}

/// <summary>vg13 /obj/item/deployable_wild_hornet_hive: becomes a hornet hive once dropped, thrown or set down.</summary>
[RegisterComponent]
public sealed partial class VgDeployableHiveComponent : Component
{
    [DataField]
    public EntProtoId Hive = "VgApiaryWildHornetDeployable";
}

/// <summary>vg13 honeycomb authentify()/verify(): what a harvested comb held, to tell real ones from tampered ones.</summary>
[RegisterComponent]
public sealed partial class VgHoneycombComponent : Component
{
    [ViewVariables]
    public Dictionary<string, float> Authentic = new();
}
