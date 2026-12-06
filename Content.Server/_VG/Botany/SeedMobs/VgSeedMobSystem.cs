using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.Lighting;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Ghost.Roles.Raffles;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.SeedMobs;
using Content.Shared._VG.Life;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Species;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany.SeedMobs;

/// <summary>
///     vg13 seed_mobs.dm (harvests that come out as mobs, asking the ghosts for a player), and the mobs themselves:
///     the diona nymph (monkey/diona.dm) and the walking mushroom (monkey.dm).
/// </summary>
public sealed class VgSeedMobSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgGrownSystem _grown = default!;
    [Dependency] private VgHydroTraySystem _tray = default!;
    [Dependency] private VgLightLevelSystem _light = default!;
    [Dependency] private VgNutritionSystem _nutrition = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgSpeciesSystem _species = default!;

    /// <summary>vg13 spawn(675) before a mob nobody took expires.</summary>
    private static readonly TimeSpan KillInactiveDelay = TimeSpan.FromSeconds(67.5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDionaNymphComponent, VgLifeTickEvent>(OnNymphLife);
        SubscribeLocalEvent<VgDionaNymphComponent, VgNymphFertilizeActionEvent>(OnFertilize);
        SubscribeLocalEvent<VgDionaNymphComponent, VgNymphEatWeedsActionEvent>(OnEatWeeds);
        SubscribeLocalEvent<VgDionaNymphComponent, VgNymphEvolveActionEvent>(OnEvolve);
        SubscribeLocalEvent<VgDionaNymphComponent, VgNymphStealBloodActionEvent>(OnStealBlood);
        SubscribeLocalEvent<VgMoshrumComponent, VgLifeTickEvent>(OnMoshrumLife);
    }

    private void Self(EntityUid uid, string key, params (string, object)[] args)
    {
        _vgPopup.Self(uid, Loc.GetString(key, args), null);
    }

    private void Visible(EntityUid uid, string others, string self, params (string, object)[] args)
    {
        _vgPopup.Visible(uid, Loc.GetString(others, args), Loc.GetString(self, args), null);
    }

    #region Harvest

    /// <summary>vg13 generate_product() for a living product, and handle_living_product().</summary>
    public void HandleLivingProduct(EntityUid mob, VgSeedData seed, ProtoId<VgSeedPrototype>? line)
    {
        _vgPopup.Visible(mob, Loc.GetString("vg-seed-mob-disgorged", ("mob", mob)), null, null, Shared.Popups.PopupType.Medium);
        if (!seed.ProductRequiresPlayer)
            return;

        // vg13 request_player(): ghosts sign up for a minute, then one of them is picked.
        var role = new GhostRoleComponent
        {
            RoleName = Loc.GetString("vg-seed-mob-role-name", ("plant", seed.DisplayName)),
            RoleDescription = Loc.GetString("vg-seed-mob-role-description", ("plant", seed.DisplayName)),
            RaffleConfig = new GhostRoleRaffleConfig { Settings = "VgSeedMob" },
        };
        AddComp(mob, role);
        EnsureComp<GhostTakeoverAvailableComponent>(mob);

        if (!seed.ProductKillInactive)
            return;
        var timer = EnsureComp<VgSeedMobTimerComponent>(mob);
        timer.DieAt = _timing.CurTime + KillInactiveDelay;
        timer.Seed = seed;
        timer.Line = line;
    }

    /// <summary>vg13 handle_living_product()'s spawn(675): a mob nobody took dies, leaving seeds.</summary>
    private void KillInactive(Entity<VgSeedMobTimerComponent> ent)
    {
        RemComp<VgSeedMobTimerComponent>(ent);
        if (TryComp<MindContainerComponent>(ent, out var mind) && mind.HasMind || _mobState.IsDead(ent))
            return;

        _mobState.ChangeMobState(ent, MobState.Dead);
        RemComp<GhostTakeoverAvailableComponent>(ent);
        RemComp<GhostRoleComponent>(ent);
        _vgPopup.Visible(ent, Loc.GetString("vg-seed-mob-expires", ("mob", ent.Owner)), null, null);

        var coords = Transform(ent).Coordinates;
        if (ent.Comp.Seed is not { } seed)
            return;
        if (seed.MobDrop is { } drop)
            Spawn(drop, coords);
        else
            _grown.SpawnPacket(seed, coords, ent.Comp.Line);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgSeedMobTimerComponent>();
        while (query.MoveNext(out var uid, out var timer))
        {
            if (now >= timer.DieAt)
                KillInactive((uid, timer));
        }
    }

    #endregion

    #region Growing up

    /// <summary>vg13 evolve() and the moshrum's growth: a new adult body of the species takes the mob's mind and name.</summary>
    private void GrowInto(EntityUid mob, EntProtoId adultProto)
    {
        var coords = _transform.GetMoverCoordinates(mob);
        var adult = Spawn(adultProto, coords);
        _meta.SetEntityName(adult, Name(mob));
        if (_mind.TryGetMind(mob, out var mindId, out var mind))
            _mind.TransferTo(mindId, adult, mind: mind);

        // vg13 drop_all().
        foreach (var held in _hands.EnumerateHeld(mob).ToArray())
            _hands.TryDrop(mob, held, checkActionBlocker: false);
        if (_inventory.TryGetContainerSlotEnumerator(mob, out var slots))
        {
            while (slots.MoveNext(out var slot))
            {
                if (slot.ContainedEntity is { } item)
                    _container.Remove(item, slot, destination: coords);
            }
        }

        QueueDel(mob);
    }

    #endregion

    #region Diona nymph

    /// <summary>vg13 monkey handle_chemicals_in_body() for an alien monkey: light feeds and heals it.</summary>
    private void OnNymphLife(Entity<VgDionaNymphComponent> ent, ref VgLifeTickEvent args)
    {
        if (_mobState.IsDead(ent))
            return;

        var lightAmount = _container.IsEntityInContainer(ent) ? 0f : _light.GetLumcount(ent) * 10f - 5f;
        var nutrition = _nutrition.GetNutrition(ent);
        _nutrition.AddNutrition(ent, MathF.Min(lightAmount, ent.Comp.MaxNutrition - nutrition));

        if (lightAmount <= 2)
            return;
        var heal = new DamageSpecifier();
        heal.DamageDict["Brute"] = -1;
        heal.DamageDict["Toxin"] = -1;
        heal.DamageDict["Oxygen"] = -1;
        _damageable.TryChangeDamage(ent.Owner, heal, true, false);
    }

    private IEnumerable<Entity<VgHydroTrayComponent>> TraysInReach(EntityUid uid)
    {
        foreach (var tray in _lookup.GetEntitiesInRange<VgHydroTrayComponent>(Transform(uid).Coordinates, 1.5f))
            yield return tray;
    }

    /// <summary>vg13 fertilize_plant().</summary>
    private void OnFertilize(Entity<VgDionaNymphComponent> ent, ref VgNymphFertilizeActionEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        var trays = TraysInReach(ent).Where(t => t.Comp.NutrientLevel < 100).ToList();
        if (trays.Count == 0)
        {
            Self(ent, "vg-nymph-no-fertilize");
            return;
        }

        var target = trays[_random.Next(trays.Count)];
        _nutrition.AddNutrition(ent, -25);
        _tray.AddNutrient(target, 100);
        Visible(ent, "vg-nymph-fertilize-others", "vg-nymph-fertilize-self", ("nymph", ent.Owner), ("tray", target.Owner));
    }

    /// <summary>vg13 eat_weeds().</summary>
    private void OnEatWeeds(Entity<VgDionaNymphComponent> ent, ref VgNymphEatWeedsActionEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        var trays = TraysInReach(ent).Where(t => t.Comp.WeedLevel > 0).ToList();
        if (trays.Count == 0)
        {
            Self(ent, "vg-nymph-no-weeds");
            return;
        }

        var target = trays[_random.Next(trays.Count)];
        _tray.AddWeeds(target, -50);
        Visible(ent, "vg-nymph-weeds-others", "vg-nymph-weeds-self", ("nymph", ent.Owner), ("tray", target.Owner));
    }

    /// <summary>vg13 evolve().</summary>
    private void OnEvolve(Entity<VgDionaNymphComponent> ent, ref VgNymphEvolveActionEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (_mobState.IsDead(ent))
        {
            Self(ent, "vg-nymph-evolve-dead");
            return;
        }

        if (ent.Comp.Donors.Count < ent.Comp.DonorsToEvolve)
        {
            Self(ent, "vg-nymph-evolve-not-ready");
            return;
        }

        if (_nutrition.GetNutrition(ent) < ent.Comp.NutritionToEvolve)
        {
            Self(ent, "vg-nymph-evolve-hungry");
            return;
        }

        Visible(ent, "vg-nymph-evolve-others", "vg-nymph-evolve-self", ("nymph", ent.Owner));
        GrowInto(ent, ent.Comp.Adult);
    }

    /// <summary>vg13 steal_blood() and update_progression().</summary>
    private void OnStealBlood(Entity<VgDionaNymphComponent> ent, ref VgNymphStealBloodActionEvent args)
    {
        if (args.Handled)
            return;
        var target = args.Target;
        if (!HasComp<VgSpeciesComponent>(target) || Name(target) == Name(ent))
            return;
        args.Handled = true;

        if (_species.Get(target) is { NoBlood: true })
        {
            Self(ent, "vg-nymph-no-blood");
            return;
        }

        if (!ent.Comp.Donors.Add(Name(target)))
        {
            Self(ent, "vg-nymph-nothing-new");
            return;
        }

        Visible(ent, "vg-nymph-steal-others", "vg-nymph-steal-self", ("nymph", ent.Owner), ("target", target));
        var progress = ent.Comp.Donors.Count;
        if (progress <= 5)
            Self(ent, $"vg-nymph-progress-{progress}");
    }

    #endregion

    #region Walking mushroom

    /// <summary>vg13 monkey/mushroom Life(): while played, it grows (slower in the light) into a mushroom person.</summary>
    private void OnMoshrumLife(Entity<VgMoshrumComponent> ent, ref VgLifeTickEvent args)
    {
        if (_mobState.IsDead(ent) || !TryComp<MindContainerComponent>(ent, out var mind) || !mind.HasMind)
            return;

        var light = _container.IsEntityInContainer(ent) ? 0f : _light.GetLumcount(ent) * 10f;
        var divisor = 10f * light > 1f ? light : 1f;
        ent.Comp.Growth = Math.Clamp(ent.Comp.Growth + _random.Next(1, 4) / divisor, 0f, 100f);
        if (ent.Comp.Growth < 100)
            return;

        ent.Comp.Growth = 0;
        GrowInto(ent, ent.Comp.Adult);
    }

    #endregion
}

/// <summary>vg13 product_kill_inactive: when a harvested mob nobody took expires.</summary>
[RegisterComponent]
public sealed partial class VgSeedMobTimerComponent : Component
{
    [DataField]
    public TimeSpan DieAt;

    public VgSeedData? Seed;

    public ProtoId<VgSeedPrototype>? Line;
}
