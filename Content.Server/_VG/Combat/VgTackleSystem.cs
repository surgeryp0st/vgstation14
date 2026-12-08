// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server.Hands.Systems;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Objects;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Buckle.Components;
using Content.Shared.Clothing;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.Components;
using Content.Shared._VG.Species;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Combat;

/// <summary>
///     vg13 tackling (carbon/combat.dm doTackle(), throw_impact(), to_bump()): in throw mode with an empty hand on
///     disarm intent, a click throws you at it, knocked down, a few tiles. A standing mob in the way is tackled: each
///     side rolls between half and all of its tackle force or defense, and whoever comes off worse is knocked down
///     (the tackled mob also takes the difference as brute). Anything else in the way hurts you.
/// </summary>
public sealed class VgTackleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private Content.Shared.Maps.TurfSystem _turf = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgShieldSystem _shields = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private VgTileMovementSystem _tiles = default!;

    /// <summary>vg13 delayNextThrow(10).</summary>
    private static readonly TimeSpan TackleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RunningWindow = TimeSpan.FromSeconds(1);
    private static readonly SoundSpecifier HurtSound = new SoundCollectionSpecifier("TrayHit");
    private static readonly SoundSpecifier ClownHonk = new SoundPathSpecifier("/Audio/Items/bikehorn.ogg");
    private static readonly ProtoId<DamageTypePrototype> Brute = "Brute";

    /// <summary>vg13 offenseTackleBonus(), defenseTackleBonus() and rangeTackleBonus() of the clothing that has them.</summary>
    private static readonly Dictionary<string, (float Offense, float Defense, float Range)> Clothing = new()
    {
        ["ClothingHeadHelmetRiot"] = (10, 10, 0),
        ["ClothingOuterArmorRiot"] = (15, 20, 0),
    };

    public override void Initialize()
    {
        SubscribeNetworkEvent<VgTackleRequestEvent>(OnRequest);
        SubscribeLocalEvent<VgTacklingComponent, VgThrownImpactedEvent>(OnImpacted);
    }

    private void OnRequest(VgTackleRequestEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user || !TryComp<VgIntentComponent>(user, out var intent)
            || !intent.ThrowMode || intent.Intent != VgIntent.Disarm || _hands.GetActiveItem(user) != null)
            return;
        DoTackle(user, _transform.ToMapCoordinates(GetCoordinates(ev.Target)));
    }

    /// <summary>vg13 /mob/living/carbon/doTackle(A).</summary>
    public bool DoTackle(EntityUid user, MapCoordinates target)
    {
        var tackler = EnsureComp<VgTacklerComponent>(user);
        if (_timing.CurTime < tackler.NextTackle)
            return false;
        tackler.NextTackle = _timing.CurTime + TackleDelay;
        _combat.SetThrowMode(user, false);

        if (!HasFooting(user))
        {
            _vgPopup.Self(user, Loc.GetString("vg-tackle-footing"), null);
            return false;
        }
        if (_cuffs.IsCuffed(user) || _standing.IsDown(user) || !_mobState.IsAlive(user)
            || TryComp<BuckleComponent>(user, out var buckle) && buckle.Buckled)
            return false;

        var range = TackleRange(user);
        var running = TryComp<VgTileMoverComponent>(user, out var mover) && _timing.CurTime <= mover.LastMovement + RunningWindow;
        var tackling = EnsureComp<VgTacklingComponent>(user);
        tackling.Running = running;
        tackling.Started = _timing.CurTime;
        // vg13: knockdown = max(knockdown, 2), past knockdown immunity.
        _status.Knockdown(user, 2);
        if (_tiles.ThrowAtTarget(user, target, range, 1, user))
            return true;
        RemComp<VgTacklingComponent>(user);
        return false;
    }

    /// <summary>vg13: "You need more footing to do that!" in space.</summary>
    private bool HasFooting(EntityUid user)
    {
        var xform = Transform(user);
        return xform.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var gridComp)
            && _maps.TryGetTileRef(grid, gridComp, xform.Coordinates, out var tile) && !tile.Tile.IsEmpty
            && !_turf.IsSpace(tile);
    }

    /// <summary>vg13 throw_impact() and to_bump() while tackling.</summary>
    private void OnImpacted(Entity<VgTacklingComponent> ent, ref VgThrownImpactedEvent args)
    {
        var tackling = ent.Comp;
        RemCompDeferred<VgTacklingComponent>(ent);
        if (args.Hit is not { } hit || _timing.CurTime > tackling.Started + TimeSpan.FromSeconds(10))
            return;

        // A standing mob: tackled. vg13 flies the lying tackler onto its tile (hit_check()), so there's no bump.
        if (HasComp<MobStateComponent>(hit) && !_standing.IsDown(hit))
        {
            Tackle(ent, hit, tackling.Running);
            return;
        }

        // vg13 to_bump(): anything else in the way hurts (tackleGetHurt()); it is tackled() (nothing more yet).
        GetHurt(ent);
    }

    private void Tackle(EntityUid user, EntityUid target, bool running)
    {
        var them = Identity(target);
        var you = Identity(user);
        _vgPopup.Visible(user, Loc.GetString("vg-tackle-tackles", ("user", you), ("target", them)),
            Loc.GetString("vg-tackle-tackles", ("user", you), ("target", them)), null);
        var force = TackleForce(user, running);
        var defense = TackleDefense(target, user);
        var rngForce = Rand(force / 2, force);
        var rngDefense = Rand(defense / 2, defense);

        // vg13: the tackler goes down for up to 4 ticks if the defense won out.
        var knock = Math.Max(0, rngDefense - rngForce) / 10f;
        if (knock > 0)
            _status.Knockdown(user, Math.Min(4, knock));

        knock = Math.Max(0, rngForce - rngDefense);
        if (knock <= 0)
            return;
        knock /= 10f;
        _status.Knockdown(target, Math.Min(3, knock));
        if (VgMutations.Has(EntityManager, user, VgMutations.Horns))
            knock += 5;
        _damageable.TryChangeDamage(target, new DamageSpecifier(_proto.Index(Brute), knock), origin: user);

        // vg13: what they hold flies three tiles off in a random direction (what knocking them down dropped stays put).
        if (!TryComp<HandsComponent>(target, out var hands))
            return;
        var from = _transform.GetMapCoordinates(user);
        foreach (var held in _hands.EnumerateHeld((target, hands)).ToList())
        {
            var dir = _random.Pick(DirectionExtensions.AllDirections).ToVec();
            var to = new MapCoordinates(from.Position + dir * 3, from.MapId);
            if (!_hands.TryDrop((target, hands), held, checkActionBlocker: false))
                continue;
            _tiles.HandThrow(target, held, to);
            _throwing.TryThrow(held, to.Position - _transform.GetWorldPosition(target), user: target);
        }
    }

    /// <summary>vg13 tackleGetHurt(): 5 to 15 brute and half that in knockdown.</summary>
    private void GetHurt(EntityUid user)
    {
        var hurt = (float) _random.Next(5, 16);
        _audio.PlayPvs(HurtSound, user, AudioParams.Default.WithVariation(0.125f));
        _damageable.TryChangeDamage(user, new DamageSpecifier(_proto.Index(Brute), hurt), origin: user);
        _status.Knockdown(user, hurt / 2);
    }

    /// <summary>BYOND rand(L, H): a whole number from L to H.</summary>
    private float Rand(float low, float high)
    {
        var lo = (int) MathF.Round(low);
        var hi = (int) MathF.Round(high);
        return hi <= lo ? lo : _random.Next(lo, hi + 1);
    }

    /// <summary>vg13 get_strength(): 1, plus hulk, the strong gene and a sportiness of 5.</summary>
    private float Strength(EntityUid uid)
    {
        var strength = 1f;
        if (VgMutations.Has(EntityManager, uid, VgMutations.Hulk))
            strength++;
        if (VgMutations.Has(EntityManager, uid, VgMutations.Strong))
            strength++;
        if (Sporty(uid))
            strength++;
        return strength;
    }

    private bool Sporty(EntityUid uid)
    {
        var sport = new VgGetSportinessEvent(1f);
        RaiseLocalEvent(uid, ref sport);
        return sport.Sportiness >= 5f;
    }

    private bool Fat(EntityUid uid) => TryComp<VgNutritionComponent>(uid, out var nutrition) && nutrition.Fat;

    /// <summary>vg13 calcTackleRange(): 3 for a carbon, a human's species and clothing instead.</summary>
    public float TackleRange(EntityUid uid)
    {
        var range = BonusRange(uid);
        if (VgMutations.Has(EntityManager, uid, VgMutations.Run))
            range += 1;
        return range;
    }

    private float BonusRange(EntityUid uid)
    {
        if (_species.Get(uid) is not { } species)
            return 3;
        var range = species.TackleRange;
        foreach (var worn in Worn(uid))
        {
            range += ClothingBonus(worn).Range;
        }
        // vg13: a suit that slows you down shortens the leap.
        if (_inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) && (_clothing.Get(suit.Value)?.Slowdown ?? 1) > 1)
            range -= 1;
        if (Sporty(uid))
            range += 1;
        return Math.Max(0, range);
    }

    /// <summary>vg13 calcTackleForce(): 50, 20 less standing still or 10 more on the move, strength, mutations and
    /// the bonus (25 for a carbon, a human's species and clothing).</summary>
    public float TackleForce(EntityUid uid, bool running)
    {
        var force = 50f + (running ? 10 : -20);
        force += Strength(uid) * 10;
        if (VgMutations.Has(EntityManager, uid, VgMutations.Hulk))
            force += 20;
        if (Fat(uid))
            force += 15;
        if (VgMutations.Has(EntityManager, uid, VgMutations.Vegan))
            force -= 15;
        if (VgMutations.Has(EntityManager, uid, VgMutations.Dwarf))
            force -= 20;
        if (_species.Get(uid) is not { } species)
            return Math.Max(0, force + 25);
        foreach (var worn in Worn(uid))
        {
            force += ClothingBonus(worn).Offense;
        }
        force += species.TacklePower;
        return Math.Max(0, force);
    }

    /// <summary>vg13 calcTackleDefense(): 50, strength, a shield that blocks, mutations and the bonus.</summary>
    public float TackleDefense(EntityUid uid, EntityUid attacker)
    {
        var defense = 50f + Strength(uid) * 10;
        if (_shields.CheckShields(uid, 15, attacker))
            defense += 35;
        if (Fat(uid))
            defense += 25;
        if (VgMutations.Has(EntityManager, uid, VgMutations.Vegan))
            defense -= 15;
        if (VgMutations.Has(EntityManager, uid, VgMutations.Clumsy))
        {
            defense -= 20;
            _audio.PlayPvs(ClownHonk, uid, AudioParams.Default.WithVolume(-7f));
        }
        if (VgMutations.Has(EntityManager, uid, VgMutations.Dwarf))
            defense -= 20;
        if (_species.Get(uid) is not { } species)
            return Math.Max(0, defense + 25);
        foreach (var worn in Worn(uid))
        {
            defense += ClothingBonus(worn).Defense;
            // vg13: magboots switched on hold you to the floor.
            if (TryComp<MagbootsComponent>(worn, out _) && _toggle.IsActivated(worn))
                defense += 40;
        }
        defense += species.TacklePower;
        return Math.Max(0, defense);
    }

    private IEnumerable<EntityUid> Worn(EntityUid uid)
    {
        var slots = _inventory.GetSlotEnumerator(uid);
        while (slots.NextItem(out var item))
        {
            yield return item;
        }
    }

    private (float Offense, float Defense, float Range) ClothingBonus(EntityUid item)
    {
        var proto = MetaData(item).EntityPrototype;
        if (proto == null)
            return default;
        if (Clothing.TryGetValue(proto.ID, out var bonus))
            return bonus;
        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(proto.ID))
        {
            if (Clothing.TryGetValue(parent.ID, out bonus))
                return bonus;
        }
        return default;
    }

    private EntityUid Identity(EntityUid uid) => Content.Shared.IdentityManagement.Identity.Entity(uid, EntityManager);
}
