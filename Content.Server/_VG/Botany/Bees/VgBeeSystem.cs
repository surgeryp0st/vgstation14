using System.Linq;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Body;
using Content.Shared._VG.Botany.Bees;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Popups;
using Content.Shared.Atmos;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany.Bees;

/// <summary>
///     vg13 beekeeping (bees_mob.dm, bees_datums.dm): swarms of bugs that go out from their hive to pollinate trays,
///     come home with pollen, get angry at whoever bothers them or their hive, calm down under water, merge and split,
///     and, homeless with a queen, find or build a new hive.
/// </summary>
public sealed partial class VgBeeSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgApiarySystem _apiary = default!;
    [Dependency] private VgArmorSystem _armor = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgTileMovementSystem _tile = default!;

    public static readonly ProtoId<VgBeeSpeciesPrototype> NormalBees = "VgBees";

    public const int MaxBeesPerSwarm = 20;

    /// <summary>vg13 simple_animal Life(): every 2 s.</summary>
    private static readonly TimeSpan LifeTime = TimeSpan.FromSeconds(2);

    /// <summary>vg13 start_walk_to(target, 0, 2): fast bugs step every 2 ticks.</summary>
    private static readonly TimeSpan ChaseTime = TimeSpan.FromSeconds(0.2);

    private static readonly TimeSpan StepGlide = TimeSpan.FromSeconds(0.4);

    private const int TimeToPollinate = 4;
    private const int DurationOfPollination = 8;
    private const int FatiguePerPollination = 4;
    private const int FatigueToReturn = 20;
    private const int BoredomToReturn = 30;
    private const int ExhaustionToDie = 300;
    private const int TurnsPerMove = 6;

    private static readonly SoundSpecifier BeeSound = new SoundPathSpecifier("/Audio/_VG/Effects/bees.ogg");
    private static readonly ProtoId<DamageTypePrototype> Brute = "Brute";
    private static readonly ProtoId<DamageTypePrototype> Toxin = "Toxin";

    private static readonly Direction[] Cardinals = { Direction.North, Direction.South, Direction.East, Direction.West };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBeeSwarmComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgBeeSwarmComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<VgBeeSwarmComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<VgBeeSwarmComponent, ReactionEntityEvent>(OnReaction);
        SubscribeLocalEvent<VgBeeSwarmComponent, ComponentShutdown>(OnShutdown);
    }

    public VgBeeSpeciesPrototype SpeciesOf(ProtoId<VgBeeSpeciesPrototype>? id) => _proto.Index(id ?? NormalBees);

    private VgBeeSpeciesPrototype SpeciesOf(VgBeeSwarmComponent swarm) => SpeciesOf(swarm.Species);

    #region Setup

    /// <summary>vg13 bees_presets.dm: a prototype's starting bugs.</summary>
    private void OnMapInit(Entity<VgBeeSwarmComponent> ent, ref MapInitEvent args)
    {
        var comp = ent.Comp;
        comp.NextLife = _timing.CurTime + LifeTime;
        if (comp.Bees.Count > 0 || comp.StartBees <= 0 && !comp.StartQueen)
            return;

        if (comp.StartQueen)
        {
            var queen = VgBee.Make(comp.StartSpecies, true);
            queen.Colonizing = true; // so it can start a colony if someone puts it in an empty hive
            AddBee(ent, queen, false);
        }

        for (var i = 0; i < comp.StartBees; i++)
        {
            var bee = VgBee.Make(comp.StartSpecies, false);
            bee.Damage = comp.StartDamage;
            bee.Toxic = comp.StartToxic;
            bee.Wild = comp.StartWild;
            AddBee(ent, bee, false);
        }

        MoodChange(ent, comp.StartIntent);
        UpdateDamage(ent);
    }

    /// <summary>A new, empty swarm at <paramref name="coords"/> (vg13 new /mob/living/simple_animal/bee).</summary>
    public Entity<VgBeeSwarmComponent> SpawnSwarm(EntityCoordinates coords, EntityUid? home = null)
    {
        var uid = Spawn("VgMobBeeSwarm", coords);
        var comp = Comp<VgBeeSwarmComponent>(uid);
        comp.Home = home;
        return (uid, comp);
    }

    private void OnShutdown(Entity<VgBeeSwarmComponent> ent, ref ComponentShutdown args)
    {
        // vg13 Destroy(): the bugs die with the mob, and their hive stops waiting for them.
        foreach (var bee in ent.Comp.Bees)
        {
            if (bee.Home is { } home && TryComp<VgApiaryComponent>(home, out var hive))
                hive.BeesOutside.Remove(bee);
            bee.Swarm = null;
        }

        ent.Comp.Bees.Clear();
    }

    /// <summary>vg13 addBee(): a bug joins the swarm.</summary>
    public void AddBee(Entity<VgBeeSwarmComponent> ent, VgBee bee, bool update = true)
    {
        ent.Comp.Bees.Add(bee);
        bee.Swarm = ent;
        ent.Comp.Home = bee.Home;
        ent.Comp.Species ??= bee.Species;
        if (update)
            UpdateDamage(ent);
    }

    /// <summary>vg13 updateDamage(): half a brute a bug, one toxin a bug plus its toxicity.</summary>
    public void UpdateDamage(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Bees.Count == 0)
            return;
        var species = SpeciesOf(comp);
        var brute = comp.Bees.Sum(b => b.Damage);
        var toxic = comp.Bees.Sum(b => b.Toxic);
        comp.PhysicalDamage = brute / 2 * species.DamageCoef;
        comp.PoisonDamage = (comp.Bees.Count + toxic / comp.Bees.Count / 100) * species.ToxicCoef;
        UpdateIcon(ent);
    }

    #endregion

    #region Looks

    private bool HasQueen(VgBeeSwarmComponent comp) => comp.Bees.Any(b => b.Queen);

    /// <summary>vg13 update_icon(): bees1-10 or bees-swarm, -feral when angry, a queen overlay, and the swarm's name.</summary>
    public void UpdateIcon(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Bees.Count == 0)
            return;
        var species = SpeciesOf(comp);
        var queen = HasQueen(comp);
        var state = species.Prefix + (comp.Bees.Count >= 15
            ? "bees-swarm"
            : $"bees{Math.Min(comp.Bees.Count - (queen ? 1 : 0), 10)}");
        var feral = comp.Intent == VgBeeIntent.OutForEnemies;
        if (feral)
            state += "-feral";
        var queenState = queen ? $"{species.Prefix}queen_bee{(feral ? "-feral" : "")}" : "";
        _appearance.SetData(ent, VgBeeVisuals.State, state);
        _appearance.SetData(ent, VgBeeVisuals.Queen, queenState);

        var mood = comp.Intent switch
        {
            VgBeeIntent.Roaming => "homeless",
            VgBeeIntent.OutForEnemies => (comp.PoisonDamage - comp.Bees.Count) / comp.Bees.Count * 100 > 51 ? "crazy" : "angry",
            _ => "none",
        };
        var name = comp.Bees.Count <= 1
            ? Loc.GetString("vg-bee-name-single", ("mood", mood), ("queen", queen), ("bee", Loc.GetString(species.CommonName)))
            : Loc.GetString("vg-bee-name-swarm", ("mood", mood), ("bees", Loc.GetString(species.CommonNamePlural)));
        _meta.SetEntityName(ent, name);
    }

    private string CommonName(VgBeeSwarmComponent comp, bool plural)
    {
        var species = SpeciesOf(comp);
        return Loc.GetString(plural ? species.CommonNamePlural : species.CommonName);
    }

    #endregion

    #region Damage

    /// <summary>vg13 adjustBruteLoss(): damage kills bugs one at a time; the swarm keeps no damage of its own.</summary>
    private void OnDamaged(Entity<VgBeeSwarmComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta)
            return;
        var amount = delta.GetTotal().Float();
        _damageable.ClearAllDamage(ent.Owner);
        Hurt(ent, amount);
        if (args.Origin is { } origin && origin != ent.Owner && !TerminatingOrDeleted(ent))
            PanicAttack(ent, origin);
    }

    public void Hurt(Entity<VgBeeSwarmComponent> ent, float amount)
    {
        var comp = ent.Comp;
        while (amount > 0 && comp.Bees.Count > 0)
        {
            var bee = _random.Pick(comp.Bees);
            if (bee.Health > amount)
            {
                bee.Health -= amount;
                amount = 0;
            }
            else
            {
                amount -= bee.Health;
                KillBee(ent, bee);
            }
        }

        if (comp.Bees.Count == 0)
        {
            QueueDel(ent);
            return;
        }

        UpdateDamage(ent);
    }

    /// <summary>vg13 /datum/bee death(): it leaves a corpse.</summary>
    private void KillBee(Entity<VgBeeSwarmComponent> ent, VgBee bee)
    {
        var species = SpeciesOf(bee.Species);
        Spawn(bee.Queen ? species.QueenCorpse : species.Corpse, Transform(ent).Coordinates);
        ent.Comp.Bees.Remove(bee);
        bee.Swarm = null;
        if (bee.Home is { } home && TryComp<VgApiaryComponent>(home, out var hive))
            hive.BeesOutside.Remove(bee);
    }

    private void OnAttacked(Entity<VgBeeSwarmComponent> ent, ref AttackedEvent args)
    {
        PanicAttack(ent, args.User);
    }

    /// <summary>vg13 reagent_act(): water calms them, toxin and insecticide kill them.</summary>
    private void OnReaction(Entity<VgBeeSwarmComponent> ent, ref ReactionEntityEvent args)
    {
        switch (args.Reagent.ID)
        {
            case "Water" or "Holywater":
                Calming(ent);
                break;
            case "Toxin":
                _vgPopup.Visible(ent, Loc.GetString("vg-bee-toxin"), null, null);
                Hurt(ent, _random.Next(40, 111));
                if (!TerminatingOrDeleted(ent))
                    PanicAttack(ent, null);
                break;
            case "insecticide":
                _vgPopup.Visible(ent, Loc.GetString("vg-bee-insecticide"), null, null);
                Hurt(ent, _random.Next(90, 181));
                if (!TerminatingOrDeleted(ent))
                    PanicAttack(ent, null);
                break;
        }
    }

    /// <summary>vg13 calming(): seven Life()s of peace, and angry bugs go home.</summary>
    public void Calming(Entity<VgBeeSwarmComponent> ent)
    {
        ent.Comp.Calmed = 7;
        if (ent.Comp.Intent != VgBeeIntent.OutForEnemies)
            return;
        _vgPopup.Visible(ent, Loc.GetString("vg-bee-calm"), null, null);
        MoodChange(ent, VgBeeIntent.HeadingHome);
    }

    /// <summary>vg13 panic_attack(): the bugs of its hive within 3 tiles go after <paramref name="source"/>.</summary>
    public void PanicAttack(Entity<VgBeeSwarmComponent> ent, EntityUid? source)
    {
        if (!SpeciesOf(ent.Comp).Angery)
            return;
        foreach (var other in _lookup.GetEntitiesInRange<VgBeeSwarmComponent>(Transform(ent).Coordinates, 3))
        {
            var comp = other.Comp;
            if (comp.Intent is VgBeeIntent.Swarm or VgBeeIntent.Building || comp.Calmed > 0)
                continue;
            if (comp.Home == ent.Comp.Home)
                MoodChange(other, VgBeeIntent.OutForEnemies, source);
        }
    }

    #endregion

    #region Moods

    /// <summary>vg13 mood_change(): every bug in the swarm takes on a mood.</summary>
    public void MoodChange(Entity<VgBeeSwarmComponent> ent, VgBeeIntent mood, EntityUid? target = null, EntityUid? home = null)
    {
        foreach (var bee in ent.Comp.Bees)
        {
            bee.Intent = mood;
            if (home != null)
                bee.Home = home;
        }

        ent.Comp.Intent = mood;
        if (target != null)
            ent.Comp.Target = target;
        if (home != null)
            ent.Comp.Home = home;
        UpdateIcon(ent);
    }

    /// <summary>vg13 /datum/bee homeCall(): go home, or with no home, calm down and roam.</summary>
    public void HomeCall(VgBee bee)
    {
        if (bee.Home != null)
            bee.Intent = VgBeeIntent.HeadingHome;
        else
        {
            bee.Fatigue = 0;
            bee.Bored = 0;
            bee.Intent = VgBeeIntent.Roaming;
        }

        if (bee.Swarm is { } swarm && TryComp<VgBeeSwarmComponent>(swarm, out var comp))
            comp.IntentChange = true;
    }

    /// <summary>vg13 /datum/bee angerAt().</summary>
    public void AngerAt(VgBee bee, EntityUid? target)
    {
        if (bee.Intent == VgBeeIntent.Swarm || bee.Swarm is not { } swarm || !TryComp<VgBeeSwarmComponent>(swarm, out var comp))
            return;
        bee.Intent = VgBeeIntent.OutForEnemies;
        comp.Target = target;
        comp.TargetTile = target is { } t ? Transform(t).Coordinates : null;
        comp.IntentChange = true;
    }

    /// <summary>vg13 UpdateIntent(): split the swarm by what each bug wants to do.</summary>
    private void UpdateIntent(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        comp.IntentChange = false;
        var byIntent = comp.Bees.GroupBy(b => b.Intent).ToDictionary(g => g.Key, g => g.ToList());
        List<VgBee> Of(VgBeeIntent intent) => byIntent.TryGetValue(intent, out var list) ? list : new();

        // A queen's swarm call overrides everything.
        if (Of(VgBeeIntent.Swarm).Count > 0)
        {
            MoodChange(ent, VgBeeIntent.Swarm, home: comp.Destination);
            return;
        }

        var homeGoers = Of(VgBeeIntent.HeadingHome);
        if (homeGoers.Count > 0)
        {
            if (homeGoers.Count == comp.Bees.Count)
                MoodChange(ent, VgBeeIntent.HeadingHome);
            else
                StepRandom(SplitSwarm(ent, homeGoers, VgBeeIntent.HeadingHome));
        }

        var pollinators = Of(VgBeeIntent.OutForPlants);
        if (pollinators.Count > 0 && !TerminatingOrDeleted(ent))
        {
            if (pollinators.Count == comp.Bees.Count)
                MoodChange(ent, VgBeeIntent.OutForPlants);
            else
                StepRandom(SplitSwarm(ent, pollinators, VgBeeIntent.OutForPlants));
        }

        if (Of(VgBeeIntent.OutForEnemies).Count > 0)
            MoodChange(ent, VgBeeIntent.OutForEnemies);
        else if (Of(VgBeeIntent.Roaming).Count > 0)
            MoodChange(ent, VgBeeIntent.Roaming);
    }

    /// <summary>vg13 MergeSwarms(): the other swarm's bugs join this one.</summary>
    public void MergeSwarms(Entity<VgBeeSwarmComponent> ent, Entity<VgBeeSwarmComponent> other)
    {
        foreach (var bee in other.Comp.Bees.ToList())
            AddBee(ent, bee, false);
        other.Comp.Bees.Clear();
        ent.Comp.VisitedPlants.UnionWith(other.Comp.VisitedPlants);
        ent.Comp.Target ??= other.Comp.Target;
        ent.Comp.Friend ??= other.Comp.Friend;
        QueueDel(other);
        UpdateDamage(ent);
    }

    /// <summary>vg13 SplitSwarm(): some bugs leave as a new swarm.</summary>
    public Entity<VgBeeSwarmComponent>? SplitSwarm(Entity<VgBeeSwarmComponent> ent, List<VgBee> bees, VgBeeIntent intent)
    {
        if (bees.Count == 0)
            return null;
        var split = SpawnSwarm(Transform(ent).Coordinates, ent.Comp.Home);
        foreach (var bee in bees)
        {
            ent.Comp.Bees.Remove(bee);
            AddBee(split, bee, false);
        }

        var comp = split.Comp;
        comp.Calmed = ent.Comp.Calmed;
        comp.Home = ent.Comp.Home;
        comp.Intent = intent;
        comp.Target = ent.Comp.Target;
        comp.VisitedPlants.UnionWith(ent.Comp.VisitedPlants);
        comp.Friend = ent.Comp.Friend;
        UpdateDamage(split);
        if (ent.Comp.Bees.Count == 0)
            QueueDel(ent);
        else
            UpdateDamage(ent);
        return split;
    }

    #endregion

    #region Moving

    private EntityCoordinates Tile(EntityUid uid)
    {
        return Transform(uid).Coordinates;
    }

    private bool SameTile(EntityUid uid, EntityCoordinates target)
    {
        return _tile.OnSameTile(uid, target);
    }

    /// <summary>vg13 step_to(): a step toward <paramref name="target"/>, trying around what's in the way.</summary>
    private bool StepTo(EntityUid uid, EntityCoordinates target, TimeSpan glide)
    {
        if (SameTile(uid, target))
            return false;
        var from = _transform.ToMapCoordinates(Transform(uid).Coordinates).Position;
        var to = _transform.ToMapCoordinates(target).Position;
        var delta = to - from;
        if (delta.LengthSquared() < 0.01f)
            return false;
        var dir = delta.GetDir();
        if (_tile.Step(uid, dir, glide))
            return true;
        return _tile.Step(uid, (Direction) (((int) dir + 1) % 8), glide) || _tile.Step(uid, (Direction) (((int) dir + 7) % 8), glide);
    }

    private void StepRandom(Entity<VgBeeSwarmComponent>? ent)
    {
        if (ent is { } swarm)
            _tile.Step(swarm, _random.Pick(Cardinals), StepGlide);
    }

    #endregion

    #region Life

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var due = new List<Entity<VgBeeSwarmComponent>>();
        var query = EntityQueryEnumerator<VgBeeSwarmComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            // Fast bugs (hornets) never stop chasing.
            if (comp.Intent == VgBeeIntent.OutForEnemies && comp.Target is { } target && now >= comp.NextChaseStep &&
                !SpeciesOf(comp).Slow && comp.Calmed <= 0 && !TerminatingOrDeleted(target))
            {
                comp.NextChaseStep = now + ChaseTime;
                StepTo(uid, Transform(target).Coordinates, ChaseTime);
            }

            if (now < comp.NextLife)
                continue;
            comp.NextLife = now + LifeTime;
            due.Add((uid, comp));
        }

        foreach (var swarm in due)
        {
            if (!TerminatingOrDeleted(swarm))
                Life(swarm);
        }
    }

    /// <summary>vg13 /mob/living/simple_animal/bee/Life().</summary>
    public void Life(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Bees.Count == 0)
        {
            QueueDel(ent);
            return;
        }

        var species = SpeciesOf(comp);
        if (!Breathe(ent, species) || TerminatingOrDeleted(ent))
            return;

        // Dying of a toxic diet.
        var toxicity = (comp.PoisonDamage - comp.Bees.Count) / comp.Bees.Count * 100;
        if (toxicity > species.ToxicThresholdDeath)
        {
            if (Pct((toxicity - 50) * 2))
                Hurt(ent, 3);
            if (TerminatingOrDeleted(ent))
                return;
        }

        if (comp.Calmed > 0)
        {
            comp.Calmed--;
            // Calm bugs split up until no swarm has more than 5.
            comp.Target = null;
            if (comp.Bees.Count > 5)
            {
                var split = new List<VgBee>();
                foreach (var bee in comp.Bees)
                {
                    if (split.Count == 0 || _random.Prob(0.33f))
                    {
                        split.Add(bee);
                        if (split.Count >= 5)
                            break;
                    }
                }

                StepRandom(SplitSwarm(ent, split, comp.Intent));
            }

            // Wild bugs get angry again right away.
            if (comp.Calmed == 0)
            {
                foreach (var bee in comp.Bees.Where(b => b.Wild))
                {
                    bee.Intent = VgBeeIntent.OutForEnemies;
                    comp.IntentChange = true;
                }
            }
        }

        if (comp.IntentChange)
            UpdateIntent(ent);
        if (TerminatingOrDeleted(ent))
            return;

        if (_random.Prob(0.01f))
        {
            if (_random.Prob(0.5f))
                _vgPopup.Visible(ent, Loc.GetString("vg-bee-buzz", ("sound", _random.Next(3))), null, null);
            _audio.PlayPvs(BeeSound, ent, AudioParams.Default.WithVolume(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(Math.Min(0.2f * comp.Bees.Count, 1f))));
        }

        Group(ent);
        if (TerminatingOrDeleted(ent))
            return;

        // Swarms split up now and then, more the bigger they are.
        if (comp.Bees.Count > 1 && comp.Pollinating <= 0 && Pct(comp.Bees.Count * 2) &&
            comp.Intent is not (VgBeeIntent.Swarm or VgBeeIntent.Building or VgBeeIntent.HeadingHome) &&
            (comp.Intent != VgBeeIntent.Roaming || !HasQueen(comp)))
        {
            StepRandom(SplitSwarm(ent, new() { _random.Pick(comp.Bees) }, comp.Intent));
        }

        if (TerminatingOrDeleted(ent))
            return;

        switch (comp.Intent)
        {
            case VgBeeIntent.OutForEnemies:
                Fight(ent, species);
                break;
            case VgBeeIntent.OutForPlants:
                Pollinate(ent);
                break;
            case VgBeeIntent.HeadingHome or VgBeeIntent.Swarm:
                GoHome(ent);
                break;
        }

        if (TerminatingOrDeleted(ent))
            return;
        if (comp.Intent == VgBeeIntent.Roaming)
            Roam(ent);
        if (comp.Intent == VgBeeIntent.Building && !TerminatingOrDeleted(ent))
            Build(ent);

        if (!TerminatingOrDeleted(ent))
        {
            Wander(ent);
            UpdateIcon(ent);
        }
    }

    private bool Pct(float percent) => _random.Prob(Math.Clamp(percent / 100f, 0f, 1f));

    /// <summary>vg13 simple_animal handle_environment(): bugs need oxygen (chill bugs nitrogen) and hate the heat.</summary>
    private bool Breathe(Entity<VgBeeSwarmComponent> ent, VgBeeSpeciesPrototype species)
    {
        var air = _atmos.GetContainingMixture(ent.Owner);
        var damage = 0f;
        if (air == null)
            damage += 2;
        else
        {
            if (air.GetMoles(Gas.Oxygen) < species.MinOxygen ||
                species.MaxOxygen > 0 && air.GetMoles(Gas.Oxygen) > species.MaxOxygen ||
                air.GetMoles(Gas.Nitrogen) < species.MinNitrogen ||
                species.MaxPlasma > 0 && air.GetMoles(Gas.Plasma) > species.MaxPlasma ||
                species.MaxCarbonDioxide > 0 && air.GetMoles(Gas.CarbonDioxide) > species.MaxCarbonDioxide)
                damage += 2;
            if (air.Temperature > species.MaxBodyTemp)
                damage += 3;
        }

        if (damage > 0)
            Hurt(ent, damage);
        return !TerminatingOrDeleted(ent);
    }

    /// <summary>vg13 simple_animal wandering: a random step every six Life()s while it's free to.</summary>
    private void Wander(Entity<VgBeeSwarmComponent> ent)
    {
        if (!ent.Comp.Wander || ent.Comp.Pollinating > 0)
            return;
        if (++ent.Comp.TurnsSinceMove < TurnsPerMove)
            return;
        ent.Comp.TurnsSinceMove = 0;
        _tile.Step(ent, _random.Pick(Cardinals), StepGlide);
    }

    /// <summary>vg13's grouping: swarms of one hive and species on one tile merge, up to 20 bugs.</summary>
    private void Group(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        foreach (var other in _lookup.GetEntitiesInRange<VgBeeSwarmComponent>(Transform(ent).Coordinates, 0.4f))
        {
            if (other.Owner == ent.Owner || TerminatingOrDeleted(other) || other.Comp.Home != comp.Home ||
                other.Comp.Species != comp.Species || comp.Bees.Count + other.Comp.Bees.Count > MaxBeesPerSwarm)
                continue;
            if (comp.Intent == VgBeeIntent.OutForEnemies)
            {
                if (_random.Prob(0.1f) && other.Comp.Intent == VgBeeIntent.OutForPlants ||
                    _random.Prob(0.6f) && other.Comp.Intent == VgBeeIntent.OutForEnemies)
                    MergeSwarms(ent, other);
            }
            else if (comp.Intent == VgBeeIntent.Building || _random.Prob(0.3f) && comp.Pollinating <= 0 &&
                     other.Comp.Pollinating <= 0 && comp.Intent == other.Comp.Intent)
            {
                MergeSwarms(ent, other);
            }
        }
    }

    /// <summary>vg13's combat: chase someone in sight, sting them when next to them, get bored.</summary>
    private void Fight(Entity<VgBeeSwarmComponent> ent, VgBeeSpeciesPrototype species)
    {
        var comp = ent.Comp;
        comp.TargetTile = null;
        if (comp.Target is { } target && !TerminatingOrDeleted(target) && !_mobState.IsDead(target) &&
            _examine.InRangeUnOccluded(ent, target, 7))
        {
            comp.TargetTile = Transform(target).Coordinates;
            comp.Wander = false;
        }
        else
        {
            FindTarget(ent);
        }

        if (comp.TargetTile is { } tile)
        {
            if (species.Slow && comp.Calmed <= 0)
                StepTo(ent, tile, StepGlide);
            if (SameTile(ent, tile))
                comp.Wander = true;
        }

        if (comp.Target is { } victim && !TerminatingOrDeleted(victim) &&
            Transform(ent).Coordinates.TryDistance(EntityManager, Transform(victim).Coordinates, out var distance) &&
            distance <= 1.5f)
        {
            AttackTarget(ent, victim, species);
        }

        foreach (var bee in comp.Bees.ToList())
        {
            if (bee.Wild)
                continue;
            if (++bee.Bored > BoredomToReturn && bee.Home != null)
                HomeCall(bee);
        }
    }

    /// <summary>vg13 FindTarget(): anyone alive in sight, but not bugs, its keeper, or (for tame bugs) lizards.</summary>
    private void FindTarget(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        comp.Target = null;
        var candidates = new List<EntityUid>();
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, 7))
        {
            if (mob.Owner == ent.Owner || HasComp<VgBeeSwarmComponent>(mob) || mob.Owner == comp.Friend ||
                _mobState.IsDead(mob) || !_examine.InRangeUnOccluded(ent, mob, 7))
                continue;
            candidates.Add(mob);
        }

        if (candidates.Count == 0)
            return;
        var target = _random.Pick(candidates);
        comp.Target = target;
        comp.TargetTile = Transform(target).Coordinates;
        if (comp.Bees.Count <= 1)
            _vgPopup.Visible(ent, Loc.GetString("vg-bee-chase-single", ("queen", HasQueen(comp)),
                ("bee", CommonName(comp, false)), ("target", target)), null, null);
        else
            _vgPopup.Visible(ent, Loc.GetString("vg-bee-chase-swarm", ("bees", CommonName(comp, true)), ("target", target)),
                null, null);
    }

    /// <summary>vg13 AttackTarget(): sealed suits and helmets (bio armour) block stings; some bugs pierce them.</summary>
    public void AttackTarget(Entity<VgBeeSwarmComponent> ent, EntityUid target, VgBeeSpeciesPrototype species, bool forcePierce = false)
    {
        var comp = ent.Comp;
        var stingProb = 100f;
        if (HasComp<VgBodyComponent>(target))
        {
            stingProb -= Math.Min(_armor.GetArmor(target, VgBodyParts.UpperTorso, VgArmorType.Bio).Armor, 70);
            stingProb -= Math.Min(_armor.GetArmor(target, VgBodyParts.Head, VgArmorType.Bio).Armor, 30);
        }

        var brute = comp.PhysicalDamage;
        var toxin = comp.PoisonDamage;
        if (!Pct(stingProb))
        {
            if (!Pct(species.PierceChance) && !forcePierce)
            {
                _vgPopup.Visible(target, Loc.GetString("vg-bee-blocked-others", ("target", target), ("bees", ent.Owner)),
                    Loc.GetString("vg-bee-blocked-self", ("bees", ent.Owner)), null);
                return;
            }

            brute *= species.PierceDamage / 100;
            toxin *= species.PierceDamage / 100;
            _vgPopup.Visible(target, Loc.GetString("vg-bee-pierce-others", ("target", target), ("bees", ent.Owner)),
                Loc.GetString("vg-bee-pierce-self", ("bees", ent.Owner)), null);
        }
        else
        {
            _vgPopup.Visible(target, Loc.GetString("vg-bee-sting-others", ("target", target), ("bees", ent.Owner)),
                Loc.GetString("vg-bee-sting-self", ("bees", ent.Owner)), null);
        }

        // vg13 applies the swarm's full damage whatever the sting.
        var damage = new DamageSpecifier();
        if (comp.PhysicalDamage > 0)
            damage.DamageDict[Brute] = comp.PhysicalDamage;
        if (comp.PoisonDamage > 0)
            damage.DamageDict[Toxin] = comp.PoisonDamage;
        if (!damage.Empty)
            _damageable.TryChangeDamage(target, damage, origin: ent);

        if (species.StingReagent is { } reagent && TryComp<BloodstreamComponent>(target, out var blood))
        {
            var solution = new Solution();
            solution.AddReagent(reagent, 1);
            _bloodstream.TryAddToBloodstream((target, blood), solution);
        }
    }

    /// <summary>vg13's pollinating: find an unvisited tray within 2 tiles, sit on it for 4 Life()s, bring its pollen home.</summary>
    private void Pollinate(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Pollinating <= 0)
        {
            comp.TargetTile = null;
            if (comp.TargetPlant is { } plant && !TerminatingOrDeleted(plant) && _examine.InRangeUnOccluded(ent, plant, 7))
            {
                comp.TargetTile = Transform(plant).Coordinates;
                comp.Wander = false;
            }
            else
            {
                comp.TargetPlant = null;
                var nearby = new List<EntityUid>();
                foreach (var tray in _lookup.GetEntitiesInRange<VgHydroTrayComponent>(Transform(ent).Coordinates, 2.5f))
                {
                    if (!tray.Comp.Dead && tray.Comp.Seed != null && !tray.Comp.LidClosed &&
                        !comp.VisitedPlants.Contains(tray) && _examine.InRangeUnOccluded(ent, tray, 2.5f))
                        nearby.Add(tray);
                }

                if (nearby.Count > 0)
                    comp.TargetPlant = _random.Pick(nearby);
                else
                    Tire(ent, 1);
            }

            if (comp.TargetTile is { } tile && comp.TargetPlant is { } target)
            {
                if (comp.Calmed <= 0 && !SameTile(ent, tile) && !StepTo(ent, tile, StepGlide))
                    Tire(ent, 1); // the way is blocked
                if (SameTile(ent, tile) && TryComp<VgHydroTrayComponent>(target, out var trayComp))
                {
                    comp.VisitedPlants.Add(target);
                    comp.Pollinating = TimeToPollinate;
                    trayComp.Pollination = DurationOfPollination; // the plant benefits right away
                }
            }
        }
        else
        {
            comp.Pollinating--;
            if (comp.Pollinating != 0)
                return;
            if (comp.TargetPlant is { } plant && TryComp<VgHydroTrayComponent>(plant, out var tray) && tray.Seed is { } seed)
            {
                foreach (var bee in comp.Bees.ToList())
                {
                    bee.Pollens.Add(seed);
                    bee.Toxins += tray.ToxinLevel;
                    bee.Fatigue += FatiguePerPollination;
                    if (bee.Fatigue > FatigueToReturn)
                        HomeCall(bee);
                }
            }

            comp.TargetPlant = null;
            comp.Wander = true;
        }
    }

    private void Tire(Entity<VgBeeSwarmComponent> ent, int amount)
    {
        foreach (var bee in ent.Comp.Bees.ToList())
        {
            bee.Fatigue += amount;
            if (bee.Fatigue > FatigueToReturn)
                HomeCall(bee);
        }
    }

    /// <summary>vg13's going home: back into the hive, or lost if it's gone or another species took it.</summary>
    private void GoHome(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        comp.Wander = false;
        if (comp.Home is not { } home || TerminatingOrDeleted(home) || !TryComp<VgApiaryComponent>(home, out var hive))
        {
            Lost(ent);
            return;
        }

        var tile = Transform(home).Coordinates;
        comp.TargetTile = tile;
        if (SameTile(ent, tile) || Transform(ent).Coordinates.TryDistance(EntityManager, tile, out var d) && d < 0.6f)
        {
            if (hive.Species == null || hive.Species == comp.Species)
            {
                foreach (var bee in comp.Bees.ToList())
                    _apiary.EnterHive((home, hive), bee);
                comp.Bees.Clear();
                QueueDel(ent);
            }
            else
            {
                Lost(ent);
            }

            return;
        }

        if (comp.Calmed <= 0 && !StepTo(ent, tile, StepGlide))
        {
            // The hive is dense: next to it is as close as a bug gets, so it goes in from there.
            if (Transform(ent).Coordinates.TryDistance(EntityManager, tile, out var dist) && dist <= 1.5f &&
                (hive.Species == null || hive.Species == comp.Species))
            {
                foreach (var bee in comp.Bees.ToList())
                    _apiary.EnterHive((home, hive), bee);
                comp.Bees.Clear();
                QueueDel(ent);
            }
        }
    }

    private void Lost(Entity<VgBeeSwarmComponent> ent)
    {
        _vgPopup.Visible(ent, Loc.GetString("vg-bee-lost"), null, null);
        ent.Comp.Home = null;
        MoodChange(ent, VgBeeIntent.Roaming);
    }

    /// <summary>vg13's homeless bugs: a queen gathers a following and finds or builds a hive; queenless ones tire out.</summary>
    private void Roam(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        comp.Wander = true;
        foreach (var bee in comp.Bees)
            bee.Home = null;
        comp.Home = null;

        var queens = comp.Bees.Where(b => b.Queen).ToList();
        if (queens.Count > 0)
        {
            if (comp.Bees.Count < MaxBeesPerSwarm)
                Gather(ent);

            if (comp.Bees.Count >= 11)
            {
                foreach (var hive in _lookup.GetEntitiesInRange<VgApiaryComponent>(Transform(ent).Coordinates, 3.5f))
                {
                    if (!CanColonize(hive))
                        continue;
                    MoodChange(ent, VgBeeIntent.Swarm, home: hive);
                    comp.Destination = hive;
                    _apiary.Reserve(hive, ent);
                    queens[0].Colonizing = true;
                    return;
                }

                foreach (var queen in queens)
                {
                    if (++queen.Searching <= 60)
                        continue;
                    // No decent home nearby after a while: build one.
                    var spots = FreeFloorAround(ent, 2);
                    if (spots.Count > 0)
                    {
                        comp.Building = _random.Pick(spots);
                        MoodChange(ent, VgBeeIntent.Building);
                    }

                    break;
                }
            }
        }
        else
        {
            // Queenless swarms die of exhaustion, unless they're wild.
            var tired = 0;
            foreach (var bee in comp.Bees)
            {
                if (!bee.Wild && ++bee.Exhaustion > ExhaustionToDie)
                    tired++;
            }

            if (tired > 0)
                Hurt(ent, tired);
        }
    }

    /// <summary>vg13: homeless bugs of its species within 3 tiles come closer.</summary>
    private void Gather(Entity<VgBeeSwarmComponent> ent)
    {
        var here = Transform(ent).Coordinates;
        foreach (var other in _lookup.GetEntitiesInRange<VgBeeSwarmComponent>(here, 3))
        {
            if (other.Owner != ent.Owner && other.Comp.Species == ent.Comp.Species &&
                other.Comp.Intent == VgBeeIntent.Roaming && !SameTile(other, here))
                StepTo(other, here, StepGlide);
        }
    }

    /// <summary>vg13 exile_swarm() for a homeless queen: an empty, unreserved hive.</summary>
    private bool CanColonize(Entity<VgApiaryComponent> hive)
    {
        var comp = hive.Comp;
        if (comp.Wild != 0 || comp.ReservedBy != null && _timing.CurTime < comp.ReservedUntil)
            return false;
        return comp.QueensInside <= 0 && !comp.BeesOutside.Any(b => b.Queen);
    }

    private List<EntityCoordinates> FreeFloorAround(EntityUid uid, int range)
    {
        var result = new List<EntityCoordinates>();
        var xform = Transform(uid);
        for (var x = -range; x <= range; x++)
        {
            for (var y = -range; y <= range; y++)
            {
                var coords = xform.Coordinates.Offset(new Vector2(x, y));
                if (_apiary.FreeFloor(coords))
                    result.Add(coords);
            }
        }

        return result;
    }

    /// <summary>vg13's building: the queen's swarm goes to its spot and works on a wild hive there.</summary>
    private void Build(Entity<VgBeeSwarmComponent> ent)
    {
        var comp = ent.Comp;
        comp.Wander = false;
        if (!HasQueen(comp) || comp.Building is not { } building)
        {
            MoodChange(ent, VgBeeIntent.Roaming);
            return;
        }

        if (comp.Bees.Count < MaxBeesPerSwarm)
            Gather(ent);
        if (!SameTile(ent, building))
        {
            StepTo(ent, building, StepGlide);
            return;
        }

        _apiary.WorkOnWildHive(ent, SpeciesOf(comp));
    }

    #endregion
}
