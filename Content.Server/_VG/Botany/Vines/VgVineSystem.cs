using System.Linq;
using System.Numerics;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Body;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Vines;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Species;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Temperature;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Maps;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany.Vines;

/// <summary>vg13 hydroponics/spreading: spreading.dm, spreading_growth.dm and spreading_response.dm.</summary>
public sealed class VgVineSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private OccluderSystem _occluder = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private Content.Shared.Tag.TagSystem _tag = default!;
    [Dependency] private Content.Shared.Storage.EntitySystems.SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgArmorSystem _armor = default!;
    [Dependency] private VgGrownSystem _grown = default!;
    [Dependency] private VgHydroTraySystem _tray = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 SSplant's wait.</summary>
    private static readonly TimeSpan TickTime = TimeSpan.FromSeconds(3);

    /// <summary>vg13 CREEPER_GROWTH_DISTANCE_LIMIT.</summary>
    private const int CreeperGrowthDistanceLimit = 4;

    private static readonly ProtoId<DamageTypePrototype> Brute = "Brute";

    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgVineComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgVineComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgVineComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgVineComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgVineComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<VgVineComponent, TileFireEvent>(OnFire);
        SubscribeLocalEvent<VgVineComponent, StepTriggerAttemptEvent>(OnStepAttempt);
        SubscribeLocalEvent<VgVineComponent, StepTriggeredOnEvent>(OnStepped);
        SubscribeLocalEvent<VgVineComponent, UnstrapAttemptEvent>(OnUnstrapAttempt);
        SubscribeLocalEvent<VgVineComponent, StrapAttemptEvent>(OnStrapAttempt);
    }

    private void Self(EntityUid uid, string key, params (string, object)[] args)
    {
        _vgPopup.Self(uid, Loc.GetString(key, args), null);
    }

    /// <summary>vg13 prob(): a percentage, clamped to 0-100.</summary>
    private bool Pct(float percent) => _random.Prob(Math.Clamp(percent / 100f, 0f, 1f));

    #region Setup

    /// <summary>vg13 plantsegment/New(): a vine of <paramref name="seed"/>, its patch started at <paramref name="epicenter"/>.</summary>
    public EntityUid SpawnVine(EntityCoordinates coords, VgSeedData seed, ProtoId<VgSeedPrototype>? line,
        Vector2i? epicenter = null, bool startMature = false)
    {
        var uid = Spawn("VgVine", coords);
        var comp = Comp<VgVineComponent>(uid);
        Setup((uid, comp), seed, line, epicenter, startMature);
        return uid;
    }

    /// <summary>vg13 hydro_tray_process: a spreading line grows a vine on its tray's tile, unless one is there.</summary>
    public void SpreadFromTray(EntityUid tray, VgSeedData seed, ProtoId<VgSeedPrototype>? line)
    {
        var coords = Transform(tray).Coordinates;
        foreach (var other in _lookup.GetEntitiesInRange<VgVineComponent>(coords, 0.3f))
        {
            if (!TerminatingOrDeleted(other))
                return;
        }

        SpawnVine(coords, seed.Clone(), line);
        Log.Info($"{(seed.Spread == 1 ? "Creeper vines" : "Space vines")} ({seed.DisplayName}) spread out of {ToPrettyString(tray)}");
    }

    private void OnMapInit(Entity<VgVineComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Seed != null)
            return;
        var proto = ent.Comp.Line ?? ent.Comp.DefaultSeed;
        if (!_proto.TryIndex(proto, out var seed))
        {
            QueueDel(ent);
            return;
        }

        Setup(ent, seed.Seed, seed.ID, null, ent.Comp.StartMature);
    }

    private Vector2i? Tile(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;
        return _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
    }

    private void Setup(Entity<VgVineComponent> ent, VgSeedData seed, ProtoId<VgSeedPrototype>? line, Vector2i? epicenter, bool startMature)
    {
        var comp = ent.Comp;
        comp.Seed = seed;
        comp.Line = line;
        if ((epicenter ?? Tile(ent)) is { } tile)
        {
            comp.Epicenter = tile;
            comp.HasEpicenter = true;
        }

        _meta.SetEntityName(ent, Loc.GetString("vg-vine-name", ("seed", seed.SeedName)));
        comp.MaxHealth = MathF.Max(1, MathF.Round(seed.Endurance / 2));
        comp.LimitedGrowth = seed.Spread == 1;
        comp.MatureTime = (int) MathF.Ceiling(seed.Maturation / 2);
        comp.SpreadChance = MathF.Round(40 + TriangularSeq(seed.Potency * 2, 30));
        comp.SpreadDistanceLimit = comp.LimitedGrowth
            ? Math.Clamp((int) MathF.Ceiling((25 - seed.Maturation) / 6), 1, CreeperGrowthDistanceLimit)
            : 0;
        if (startMature)
        {
            comp.Health = comp.MaxHealth;
            comp.MatureTime = 0;
        }

        UpdateIcon(ent);
    }

    /// <summary>vg13 triangular_seq(): diminishing returns.</summary>
    private static float TriangularSeq(float input, float scale)
    {
        if (input < 0)
            return -TriangularSeq(-input, scale);
        var mult = input / scale;
        var trinum = (MathF.Sqrt(8 * mult + 1) - 1) / 2;
        return trinum * scale;
    }

    #endregion

    #region Looks

    public bool IsMature(VgVineComponent comp) => comp.Health >= comp.MaxHealth / 2 && comp.Age > comp.MatureTime;

    private int Distance(VgVineComponent comp, Vector2i tile)
    {
        if (!comp.HasEpicenter)
            return 0;
        var d = tile - comp.Epicenter;
        return Math.Max(Math.Abs(d.X), Math.Abs(d.Y));
    }

    /// <summary>vg13 update_icon(): how lush it is, its colour, whether it blocks sight, and its glow.</summary>
    private void UpdateIcon(Entity<VgVineComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Seed is not { } seed)
            return;

        int lush;
        if (comp.Harvest)
            lush = 4;
        else if (comp.Age > comp.MatureTime)
            lush = comp.Age >= 2 * comp.MatureTime ? 3 : 2;
        else
            lush = 1;

        if (comp.SpreadDistanceLimit > 0 && Tile(ent) is { } tile)
        {
            var atFringe = Distance(comp, tile);
            if (atFringe >= MathF.Round(comp.SpreadDistanceLimit * 0.9f))
                lush--;
            if (atFringe >= MathF.Round(comp.SpreadDistanceLimit * 0.7f))
                lush--;
        }

        if (comp.Health < comp.MaxHealth)
            lush -= (int) MathF.Round(-(comp.Health - comp.MaxHealth) / (comp.MaxHealth / 3));
        lush = Math.Max(1, lush);

        Color? color = null;
        if (seed.Hematophage && seed.Ligneous)
            color = Color.FromHex("#804040");
        else if (seed.Hematophage)
            color = Color.FromHex("#800000");
        else if (seed.Ligneous)
            color = Color.FromHex("#808080");

        comp.Variant = _random.Next(1, 4);
        var state = lush switch
        {
            1 => "Light",
            2 => "Med",
            3 => "Hvy",
            _ => "Hvst",
        } + comp.Variant;
        _appearance.SetData(ent, VgVineVisuals.State, state);
        _appearance.SetData(ent, VgVineVisuals.Color, color ?? Color.White);
        _occluder.SetEnabled(ent, lush >= 3 && !comp.LimitedGrowth);

        // vg13: a bioluminescent line glows once mature.
        if (seed.Biolum && seed.BiolumColour is { } glow && IsMature(comp))
        {
            var light = _light.EnsureLight(ent);
            _light.SetRadius(ent, 1 + MathF.Round(seed.Potency / 20), light);
            _light.SetColor(ent, glow, light);
            _light.SetEnabled(ent, true, light);
        }
        else if (TryComp<PointLightComponent>(ent, out var light))
        {
            _light.SetEnabled(ent, false, light);
        }
    }

    private void OnExamined(Entity<VgVineComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Seed is not { } seed)
            return;
        if (seed.Voracious == 2)
            args.PushMarkup(Loc.GetString("vg-vine-examine-voracious"));
        if (seed.Stinging)
            args.PushMarkup(Loc.GetString("vg-vine-examine-stinging"));
        if (seed.Thorny)
            args.PushMarkup(Loc.GetString("vg-vine-examine-thorny"));
        if (seed.Ligneous)
            args.PushMarkup(Loc.GetString("vg-vine-examine-ligneous"));
        if (seed.Hematophage)
            args.PushMarkup(Loc.GetString("vg-vine-examine-hematophage"));
        if (ent.Comp.Harvest)
            args.PushMarkup(Loc.GetString("vg-vine-examine-harvest", ("seed", seed.SeedName)));
    }

    #endregion

    #region Growth

    /// <summary>vg13 get_cardinal_neighbors() and update_neighbors(): free floor next to it it may grow onto.</summary>
    private List<EntityCoordinates> Neighbors(Entity<VgVineComponent> ent)
    {
        var result = new List<EntityCoordinates>();
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp) || Tile(ent) is not { } here)
            return result;

        foreach (var dir in new[] { new Vector2i(0, 1), new Vector2i(0, -1), new Vector2i(1, 0), new Vector2i(-1, 0) })
        {
            var pos = here + dir;
            if (ent.Comp.SpreadDistanceLimit > 0 && Distance(ent.Comp, pos) > ent.Comp.SpreadDistanceLimit)
                continue;
            if (!_map.TryGetTileRef(grid, gridComp, pos, out var tileRef) || _turf.IsSpace(tileRef))
                continue;
            if (_turf.IsTileBlocked(tileRef, CollisionGroup.Impassable))
                continue;
            var anchored = _map.GetAnchoredEntitiesEnumerator(grid, gridComp, pos);
            var taken = false;
            while (anchored.MoveNext(out var other))
            {
                if (HasComp<VgVineComponent>(other))
                {
                    taken = true;
                    break;
                }
            }

            if (!taken)
                result.Add(_map.GridTileToLocal(grid, gridComp, pos));
        }

        return result;
    }

    /// <summary>vg13 plantsegment process().</summary>
    public void Process(Entity<VgVineComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Seed is not { } seed)
        {
            QueueDel(ent);
            return;
        }

        // vg13: kudzu lives at 0 kPa (venting doesn't kill it) and needs no light, but too much pressure or the wrong
        // temperature hurts it.
        if (_atmos.GetContainingMixture(ent.Owner) is { } air)
        {
            if (air.Pressure > seed.HighKpaTolerance)
                comp.Health -= _random.Next(5, 11);
            if (MathF.Abs(air.Temperature - seed.IdealHeat) > seed.HeatTolerance)
            {
                comp.Health -= _random.Next(5, 11);
                TryBreak(ent);
                return;
            }
        }

        if (comp.Health < comp.MaxHealth)
            comp.Health = MathF.Min(comp.MaxHealth, comp.Health + _random.Next(3, 6));

        if (_random.Prob(0.8f))
            comp.Age++;

        if (!comp.Harvest && _random.Prob(0.03f) && comp.Age > comp.MatureTime + seed.Production)
        {
            comp.Harvest = true;
            if (seed.HarvestRepeat == 2)
                AutoHarvest(ent);
        }

        UpdateIcon(ent);

        if (IsMature(comp) && SpecialCooldown(comp))
        {
            if (Victim(ent) is { } victim)
            {
                if (Transform(victim).Coordinates.TryDistance(EntityManager, Transform(ent).Coordinates, out var dist) && dist > 0.5f)
                {
                    _buckle.Unbuckle(victim, null);
                    Self(victim, "vg-vine-broke-free", ("vine", ent.Owner));
                }
                else if (HasComp<VgSpeciesComponent>(victim))
                {
                    ChemInject(ent, victim);
                    CarnivorousBite(ent, victim, seed.Potency);
                }
            }
            else if (seed.Voracious == 2)
            {
                if (MobsAround(ent, 1.5f).FirstOrDefault() is { Valid: true } prey)
                    GrabMob(ent, prey);
            }
            else if (Pct(MathF.Round(seed.Potency / 2)))
            {
                if (MobsAround(ent, 0.4f).FirstOrDefault() is { Valid: true } prey)
                    GrabMob(ent, prey);
            }
        }

        if (comp.Sampled && Pct(MathF.Max(1, MathF.Round(30 / MathF.Max(seed.Production, 1)))))
            comp.Sampled = false;

        var neighbors = Neighbors(ent);
        if (IsMature(comp) && neighbors.Count > 0 && Pct(comp.SpreadChance))
        {
            // vg13: 1 to 3 children depending on yield.
            var maxSpread = Math.Clamp((int) MathF.Round(seed.Yield * 3 / 14), 1, 3);
            for (var i = 0; i < maxSpread && neighbors.Count > 0; i++)
            {
                if (!Pct(comp.SpreadChance))
                    continue;
                var target = _random.PickAndTake(neighbors);
                SpawnVine(target, seed, comp.Line, comp.HasEpicenter ? comp.Epicenter : null);
            }
        }

        TryBreak(ent);
    }

    private bool SpecialCooldown(VgVineComponent comp)
    {
        var potency = comp.Seed?.Potency ?? 0;
        var cooldown = TimeSpan.FromSeconds(MathF.Max(3f, (100 - potency) / 10f));
        return _timing.CurTime >= comp.LastSpecial + cooldown;
    }

    private IEnumerable<EntityUid> MobsAround(EntityUid vine, float range)
    {
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(vine).Coordinates, range))
        {
            if (!_mobState.IsDead(mob))
                yield return mob;
        }
    }

    private void TryBreak(Entity<VgVineComponent> ent)
    {
        if (ent.Comp.Health <= 0)
            DieOff(ent);
    }

    /// <summary>vg13 die_off(): a fruiting vine has a 10% chance to drop its harvest.</summary>
    public void DieOff(Entity<VgVineComponent> ent)
    {
        if (TerminatingOrDeleted(ent))
            return;
        if (ent.Comp.Seed is { } seed && ent.Comp.Harvest && _random.Prob(0.1f))
            GenerateProduct(ent, seed, 1f);
        QueueDel(ent);
    }

    /// <summary>vg13 generate_product(): at the picker's feet (harvest() with them next to it), else on the vine.</summary>
    private void GenerateProduct(Entity<VgVineComponent> ent, VgSeedData seed, float yieldMod, EntityUid? picker = null)
    {
        _tray.RegisterLine(seed);
        var count = (int) MathF.Round(seed.Yield * yieldMod);
        if (seed.Products.Count == 0)
            return;
        var coords = picker is { } p ? Transform(p).Coordinates : Transform(ent).Coordinates;
        for (var i = 0; i < count; i++)
            _grown.SpawnProduct(_random.Pick(seed.Products), coords, seed);
    }

    /// <summary>vg13 autoharvest() at half yield, and after_harvest().</summary>
    private void AutoHarvest(Entity<VgVineComponent> ent)
    {
        if (ent.Comp.Seed is { } seed)
            GenerateProduct(ent, seed, 0.5f);
        AfterHarvest(ent);
    }

    private void AfterHarvest(Entity<VgVineComponent> ent)
    {
        ent.Comp.Harvest = false;
        ent.Comp.Age = ent.Comp.MatureTime;
        UpdateIcon(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;
        _nextTick = _timing.CurTime + TickTime;

        var vines = new List<Entity<VgVineComponent>>();
        var query = EntityQueryEnumerator<VgVineComponent>();
        while (query.MoveNext(out var uid, out var comp))
            vines.Add((uid, comp));
        foreach (var vine in vines)
        {
            if (!TerminatingOrDeleted(vine))
                Process(vine);
        }
    }

    #endregion

    #region Interaction

    /// <summary>vg13 attackby(): sampling with wirecutters or a scalpel on help intent, else hacking at it.</summary>
    private void OnInteractUsing(Entity<VgVineComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Seed is not { } seed)
            return;

        // vg13: a plant bag picks the vine as a hand would, then scoops up the produce on the user's tile.
        if (TryComp<Content.Shared.Storage.StorageComponent>(args.Used, out var bag) &&
            bag.Whitelist?.Components?.Contains("VgGrown") == true)
        {
            args.Handled = true;
            Pick(ent, seed, args.User);
            foreach (var produce in _lookup.GetEntitiesInRange<VgGrownComponent>(Transform(args.User).Coordinates, 0.5f).ToList())
            {
                if (!_storage.Insert(args.Used, produce, out _, user: args.User, playSound: false))
                    break;
            }

            return;
        }

        // vg13: wirecutters or a scalpel, on help intent. Anything else (a hatchet, a knife; SS14 gives those the
        // scalpel's Slicing quality) hacks at the vine instead.
        var samples = _tool.HasQuality(args.Used, "Cutting")
                      || _tool.HasQuality(args.Used, "Slicing") && _tag.HasTag(args.Used, "SurgeryTool");
        if (!samples || EntityManager.System<Content.Shared._VG.Combat.VgCombatSystem>().GetIntent(args.User)
                is { } intent && intent != Content.Shared._VG.Combat.VgIntent.Help)
            return;
        args.Handled = true;

        var comp = ent.Comp;
        if (comp.Sampled)
        {
            Self(args.User, "vg-vine-sampled", ("vine", ent.Owner));
            return;
        }

        if (!IsMature(comp))
        {
            Self(args.User, "vg-vine-immature", ("vine", ent.Owner));
            return;
        }

        _grown.SpawnPacket(seed, Transform(args.User).Coordinates, comp.Line);
        comp.Health -= _random.Next(3, 6) * 5;
        comp.Sampled = true;
        TryBreak(ent);
    }

    /// <summary>vg13 attack_hand(): picking its fruit, or pulling at whoever it holds.</summary>
    private void OnInteractHand(Entity<VgVineComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Seed is not { } seed)
            return;
        args.Handled = true;

        Pick(ent, seed, args.User);
    }

    private void Pick(Entity<VgVineComponent> ent, VgSeedData seed, EntityUid user)
    {
        if (Victim(ent) is { } victim)
        {
            ManualUnbuckle(ent, victim, user);
            return;
        }

        if (!ent.Comp.Harvest)
            return;
        Self(user, "vg-vine-harvest", ("plant", seed.DisplayName));
        GenerateProduct(ent, seed, 1f, user);
        AfterHarvest(ent);
    }

    /// <summary>vg13 attackby() else branch: hot or (on a soft vine) sharp things do four times their force.</summary>
    private void OnAttacked(Entity<VgVineComponent> ent, ref AttackedEvent args)
    {
        if (ent.Comp.Seed is not { } seed)
            return;
        if (!TryComp<MeleeWeaponComponent>(args.Used, out var melee))
            return;

        var force = melee.Damage.GetTotal().Float();
        var hot = new IsHotEvent();
        RaiseLocalEvent(args.Used, hot);
        var sharp = melee.Damage.VgSharpness > 0;
        ent.Comp.Health -= hot.IsHot || sharp && !seed.Ligneous ? force * 4 : force;
        UpdateIcon(ent);
        TryBreak(ent);
    }

    /// <summary>vg13 fire_act(): fire kills vines.</summary>
    private void OnFire(Entity<VgVineComponent> ent, ref TileFireEvent args)
    {
        DieOff(ent);
    }

    #endregion

    #region Snaring and hurting

    private EntityUid? Victim(EntityUid vine)
    {
        if (!TryComp<StrapComponent>(vine, out var strap))
            return null;
        return strap.BuckledEntities.FirstOrDefault() is { Valid: true } v ? v : null;
    }

    /// <summary>vg13 Crossed(): a mature vine may snare whoever walks in, and pricks and stings people.</summary>
    private void OnStepAttempt(Entity<VgVineComponent> ent, ref StepTriggerAttemptEvent args)
    {
        args.Continue = HasComp<MobStateComponent>(args.Tripper);
    }

    private void OnStepped(Entity<VgVineComponent> ent, ref StepTriggeredOnEvent args)
    {
        var comp = ent.Comp;
        if (comp.Seed is not { } seed || !IsMature(comp) || !SpecialCooldown(comp))
            return;

        var victim = args.Tripper;
        if (Pct(MathF.Round(seed.Potency / 6)))
            Entangle(ent, victim);
        if (HasComp<VgBodyComponent>(victim))
        {
            DoThorns(ent, victim, 25);
            DoSting(ent, victim, 30);
        }
    }

    /// <summary>vg13 entangle_mob(): only space vines (spread 2) snare.</summary>
    public void Entangle(Entity<VgVineComponent> ent, EntityUid victim)
    {
        if (ent.Comp.Seed is not { Spread: 2 } || Victim(ent) != null ||
            TryComp<BuckleComponent>(victim, out var buckle) && buckle.Buckled)
            return;
        if (!_buckle.TryBuckle(victim, null, ent, popup: false))
            return;
        ent.Comp.LastSpecial = _timing.CurTime;
        if (!_mobState.IsDead(victim))
            Self(victim, "vg-vine-entangle", ("variant", _random.Next(3)));
    }

    /// <summary>vg13 grab_mob(): tendrils drag someone next to it in. Magboots hold you down.</summary>
    private void GrabMob(Entity<VgVineComponent> ent, EntityUid victim)
    {
        if (ent.Comp.Seed is not { Spread: 2 } || Victim(ent) != null)
            return;
        if (TryComp<BuckleComponent>(victim, out var buckled) && buckled.Buckled)
            return;
        // Magboots (SS14 turns off being moved by pressure while they're on) hold you down.
        if (TryComp<MovedByPressureComponent>(victim, out var moved) && !moved.Enabled)
            return;

        _vgPopup.Visible(ent, Loc.GetString("vg-vine-grab", ("vine", ent.Owner), ("victim", victim)), null, null);
        _transform.SetCoordinates(victim, Transform(ent).Coordinates);
        if (_buckle.TryBuckle(victim, null, ent, popup: false))
            ent.Comp.LastSpecial = _timing.CurTime;
    }

    /// <summary>vg13 manual_unbuckle(): prob(clamp(140 - potency, 20, 100)) to get free.</summary>
    private void ManualUnbuckle(Entity<VgVineComponent> ent, EntityUid victim, EntityUid user)
    {
        // One tug per click: SS14's strap click and ours may both get here.
        if (ent.Comp.LastTug == _timing.CurTick)
            return;
        ent.Comp.LastTug = _timing.CurTick;
        var potency = ent.Comp.Seed?.Potency ?? 0;
        if (Pct(Math.Clamp(140 - potency, 20, 100)))
        {
            ent.Comp.Freeing = true;
            _buckle.Unbuckle(victim, user);
            ent.Comp.Freeing = false;
            if (victim != user)
                _vgPopup.Visible(user, Loc.GetString("vg-vine-free-others", ("user", user), ("victim", victim), ("vine", ent.Owner)),
                    Loc.GetString("vg-vine-free-self", ("victim", victim), ("vine", ent.Owner)), null);
            else
                _vgPopup.Visible(user, Loc.GetString("vg-vine-struggle-free-others", ("user", user), ("vine", ent.Owner)),
                    Loc.GetString("vg-vine-struggle-free-self", ("vine", ent.Owner)), null);
            return;
        }

        var verb = _random.Next(3);
        _vgPopup.Visible(user, Loc.GetString("vg-vine-tug-others", ("user", user), ("verb", verb), ("vine", ent.Owner)),
            Loc.GetString("vg-vine-tug-self", ("verb", verb), ("vine", ent.Owner)), null);
    }

    /// <summary>Getting out of a vine is vg13's manual_unbuckle() roll, not SS14's free unbuckle.</summary>
    private void OnUnstrapAttempt(Entity<VgVineComponent> ent, ref UnstrapAttemptEvent args)
    {
        if (ent.Comp.Freeing || args.User == null || TerminatingOrDeleted(ent))
            return;
        args.Cancelled = true;
        if (args.User is { } user)
            ManualUnbuckle(ent, args.Buckle, user);
    }

    /// <summary>Only the vine itself snares people.</summary>
    private void OnStrapAttempt(Entity<VgVineComponent> ent, ref StrapAttemptEvent args)
    {
        if (args.User != null)
            args.Cancelled = true;
    }

    /// <summary>vg13 do_thorns(): each exposed organic limb with under 5 melee armour may take 7 brute, up to three.</summary>
    private void DoThorns(Entity<VgVineComponent> ent, EntityUid victim, float chance)
    {
        if (ent.Comp.Seed is not { Thorny: true } || !TryComp<VgBodyComponent>(victim, out var body))
            return;
        var cuts = 0;
        foreach (var (zone, limb) in body.Limbs.ToArray())
        {
            if (!limb.IsExisting || !limb.IsOrganic)
                continue;
            if (_armor.GetArmor(victim, limb.BodyPart, VgArmorType.Melee).Armor >= 5 || !Pct(chance / (cuts + 1)))
                continue;
            _damageable.TryChangeDamage(victim, new DamageSpecifier(_proto.Index(Brute), 7).WithVgZone(zone));
            if (!_mobState.IsDead(victim))
                Self(victim, "vg-vine-thorns", ("limb", Loc.GetString(limb.Name)), ("vine", ent.Owner));
            if (++cuts >= 3)
                break;
        }

        ent.Comp.LastSpecial = _timing.CurTime;
    }

    private Solution Chems(VgSeedData seed, float amount)
    {
        var solution = new Solution();
        foreach (var chem in seed.Chems)
            solution.AddReagent(chem.Reagent, amount);
        return solution;
    }

    /// <summary>vg13 do_sting(): its chemicals, up to 5 units each.</summary>
    private void DoSting(Entity<VgVineComponent> ent, EntityUid victim, float chance)
    {
        if (ent.Comp.Seed is not { Stinging: true } seed || _mobState.IsDead(victim) || !Pct(chance))
            return;
        if (seed.Chems.Count > 0 && TryComp<BloodstreamComponent>(victim, out var blood))
        {
            _bloodstream.TryAddToBloodstream((victim, blood), Chems(seed, Math.Clamp(seed.Potency / 10, 1, 5)));
            Self(victim, "vg-vine-stung", ("vine", ent.Owner));
        }

        ent.Comp.LastSpecial = _timing.CurTime;
    }

    /// <summary>vg13 do_chem_inject(): its chemicals seep in, and a hematophage drinks up to 25 units of blood.</summary>
    private void ChemInject(Entity<VgVineComponent> ent, EntityUid victim)
    {
        var seed = ent.Comp.Seed!;
        if (seed.Chems.Count > 0 && !_mobState.IsDead(victim) && TryComp<BloodstreamComponent>(victim, out var blood))
        {
            Self(victim, "vg-vine-seeping");
            _bloodstream.TryAddToBloodstream((victim, blood), Chems(seed, Math.Clamp(seed.Potency / 5, 1, 5)));
            ent.Comp.LastSpecial = _timing.CurTime;
        }

        if (seed.Hematophage && TryComp<VgBodyComponent>(victim, out var body) && body.HasBlood &&
            TryComp<BloodstreamComponent>(victim, out var bloodstream) &&
            _bloodstream.TryModifyBloodLevel((victim, bloodstream), -25))
        {
            ent.Comp.LastSpecial = _timing.CurTime;
        }
    }

    /// <summary>vg13 do_carnivorous_bite(): prob(potency) to mangle a random limb.</summary>
    private void CarnivorousBite(Entity<VgVineComponent> ent, EntityUid victim, float chance)
    {
        var seed = ent.Comp.Seed!;
        if (seed.Voracious == 0 || !Pct(MathF.Min(chance, 100)))
            return;
        if (!_mobState.IsDead(victim))
            Self(victim, "vg-vine-mangle", ("vine", ent.Owner));

        var damage = MathF.Round(TriangularSeq(_random.NextFloat(seed.Potency * 0.2f, seed.Potency * 0.6f), 15));
        var spec = new DamageSpecifier(_proto.Index(Brute), damage);
        if (TryComp<VgBodyComponent>(victim, out var body) && body.Limbs.Count > 0)
        {
            var (zone, limb) = _random.Pick(body.Limbs.ToList());
            if (limb.IsExisting && limb.IsOrganic)
                spec = spec.WithVgZone(zone);
        }

        _damageable.TryChangeDamage(victim, spec);
        ent.Comp.LastSpecial = _timing.CurTime;
    }

    #endregion
}
