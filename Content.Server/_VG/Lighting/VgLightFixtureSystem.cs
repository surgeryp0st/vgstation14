// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Electrocution;
using Content.Server.Light.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Lighting;
using Content.Shared._VG.Popups;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Materials;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using System.Numerics;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Containers;
using Content.Server.Ghost;
using Content.Shared.Ghost.Components;
using Content.Shared.Atmos;

namespace Content.Server._VG.Lighting;

/// <summary>vg13 /obj/machinery/light and its frames. See <see cref="VgLightFixtureComponent"/>.</summary>
public sealed partial class VgLightFixtureSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PowerReceiverSystem _receiver = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedLightBulbSystem _bulbs = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPoweredLightSystem _fixtures = default!;
    [Dependency] private Content.Server._VG.WallMount.VgLightSwitchSystem _switches = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private Content.Shared.Tools.Systems.SharedToolSystem _tools = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private const string CuttingQuality = "Cutting";
    private static readonly EntProtoId Sparks = "EffectSparks";
    private static readonly SoundSpecifier SparkSound = new SoundCollectionSpecifier("sparks");
    private static readonly ProtoId<MaterialPrototype> Steel = "Steel";

    /// <summary>vg13 G.max_heat_protection_temperature > 360: gloves that let you take out a lit light.</summary>
    public const float GloveHeatProtection = 360f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgLightFixtureComponent, MapInitEvent>(OnMapInit, after: [typeof(PoweredLightSystem)]);
        SubscribeLocalEvent<VgLightFixtureComponent, InteractHandEvent>(OnInteractHand, before: [typeof(PoweredLightSystem), typeof(DamageOnInteractSystem)]);
        SubscribeLocalEvent<VgLightFixtureComponent, InteractUsingEvent>(OnInteractUsing, after: [typeof(PoweredLightSystem)]);
        SubscribeLocalEvent<VgLightFixtureComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgLightFixtureComponent, GhostBooEvent>(OnBoo, before: [typeof(GhostSystem)]);
        SubscribeLocalEvent<VgLightFixtureComponent, TileFireEvent>(OnTileFire);
        SubscribeLocalEvent<VgLightFrameItemComponent, AfterInteractEvent>(OnFrameAfterInteract);
        SubscribeLocalEvent<VgLightFrameItemComponent, VgLightFrameMountDoAfterEvent>(OnFrameMounted);
    }

    /// <summary>vg13 spook(): a ghost's boo makes the light flicker, rand(10, 20) times.</summary>
    private void OnBoo(Entity<VgLightFixtureComponent> ent, ref GhostBooEvent args)
    {
        if (args.Handled || !Flicker(ent, _random.Next(10, 21)))
            return;
        args.SetResponseIntensity(GhostBooIntensity.Normal);
    }

    /// <summary>vg13 flicker(): a lit, working light goes off and on <paramref name="amount"/> times, then back to what
    /// its switch says. Its switch-ons count, but they don't burn it out or set it off.</summary>
    public bool Flicker(EntityUid uid, int amount)
    {
        if (HasComp<VgLightFlickerComponent>(uid) || !Lit(uid) || !TryComp(uid, out PoweredLightComponent? light))
            return false;
        var flicker = AddComp<VgLightFlickerComponent>(uid);
        flicker.Remaining = amount;
        flicker.WasOn = light.On;
        flicker.NextToggle = _timing.CurTime;
        return true;
    }

    public bool Flickering(EntityUid uid) => HasComp<VgLightFlickerComponent>(uid);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgLightFlickerComponent, PoweredLightComponent>();
        while (query.MoveNext(out var uid, out var flicker, out var light))
        {
            if (now < flicker.NextToggle)
                continue;
            var working = _fixtures.GetBulb(uid) is { } bulb && TryComp(bulb, out LightBulbComponent? comp)
                && comp.State == LightBulbState.Normal;
            if (flicker.Remaining <= 0 || !working)
            {
                _fixtures.SetState(uid, flicker.WasOn, light);
                RemCompDeferred<VgLightFlickerComponent>(uid);
                continue;
            }
            flicker.Remaining--;
            _fixtures.SetState(uid, !light.On, light);
            flicker.NextToggle = now + TimeSpan.FromSeconds(_random.NextFloat(0.5f, 1.5f));
        }
    }

    /// <summary>vg13 fire_act(): prob(exposed_temperature - 673) of breaking the light.</summary>
    private void OnTileFire(Entity<VgLightFixtureComponent> ent, ref TileFireEvent args)
    {
        if (args.Temperature <= 673 || !_random.Prob(Math.Min(1f, (args.Temperature - 673) / 100f)))
            return;
        Break(ent);
    }

    /// <summary>vg13 broken(): the light breaks, with the sound of glass, and sparks if it was lit.</summary>
    public void Break(Entity<VgLightFixtureComponent> ent)
    {
        if (_fixtures.GetBulb(ent) is not { } bulb || !TryComp(bulb, out LightBulbComponent? comp)
            || comp.State == LightBulbState.Broken)
            return;
        _audio.PlayPvs(ent.Comp.SmashSound, ent, AudioParams.Default.WithVariation(0.125f));
        _bulbs.SetState(bulb, LightBulbState.Broken, comp);
    }

    /// <summary>vg13 broken(): a lit light that breaks throws sparks (called as its light's state changes, before the
    /// fixture goes dark).</summary>
    public void LightBroke(EntityUid bulb)
    {
        if (!_containers.TryGetContainingContainer(bulb, out var container) || !HasComp<VgLightFixtureComponent>(container.Owner)
            || !Lit(container.Owner))
            return;
        Spawn(Sparks, Transform(container.Owner).Coordinates);
        _audio.PlayPvs(SparkSound, container.Owner);
    }

    private string Fitting(EntityUid uid) =>
        Loc.GetString(VgLightFitting.LocId(TryComp(uid, out PoweredLightComponent? light) ? light.BulbType : LightBulbType.Tube));

    /// <summary>vg13 New(): with map.broken_lights, prob(break_chance) of a broken light, quietly.</summary>
    private void OnMapInit(Entity<VgLightFixtureComponent> ent, ref MapInitEvent args)
    {
        _switches.LightPutUp(ent);
        if (!_cfg.GetCVar(VgCCVars.BrokenLights) || ent.Comp.BreakChance <= 0
            || _fixtures.GetBulb(ent) is not { } bulb || !_random.Prob(ent.Comp.BreakChance / 100f))
            return;
        _bulbs.SetState(bulb, LightBulbState.Broken);
    }

    /// <summary>vg13 examine().</summary>
    private void OnExamined(Entity<VgLightFixtureComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.RgbUpgrade)
            args.PushMarkup(Loc.GetString("vg-light-rgb-examine"));
        var fitting = Fitting(ent);
        if (_fixtures.GetBulb(ent) is not { } bulb || !TryComp(bulb, out LightBulbComponent? comp))
        {
            args.PushMarkup(Loc.GetString("vg-light-fixture-examine-removed", ("fitting", fitting)));
            return;
        }
        var key = comp.State switch
        {
            LightBulbState.Burned => "vg-light-fixture-examine-burned",
            LightBulbState.Broken => "vg-light-fixture-examine-broken",
            _ => Lit(ent) ? "vg-light-fixture-examine-on" : "vg-light-fixture-examine-off",
        };
        args.PushMarkup(Loc.GetString(key, ("fitting", fitting)));
    }

    private bool Lit(EntityUid uid) => TryComp(uid, out PoweredLightComponent? light) && light.CurrentLit;

    /// <summary>vg13 has_power(): the area's lights have power and its switch is on.</summary>
    private bool HasPower(EntityUid uid) =>
        _receiver.IsPowered(uid) && TryComp(uid, out PoweredLightComponent? light) && light.On;

    /// <summary>vg13 attack_hand(): take the light out, at once, unless it's lit and would burn your hand.</summary>
    private void OnInteractHand(Entity<VgLightFixtureComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var user = args.User;
        var fitting = Fitting(ent);
        if (_fixtures.GetBulb(ent) == null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-light-fixture-no-light", ("fitting", fitting)), null);
            return;
        }
        if (Lit(ent))
        {
            if (!HeatProof(user))
            {
                _vgPopup.Self(user, Loc.GetString("vg-light-fixture-too-hot", ("fitting", fitting)), null);
                return;
            }
            _vgPopup.Self(user, Loc.GetString("vg-light-fixture-remove", ("fitting", fitting)), null);
        }
        _fixtures.EjectBulb(ent, user);
    }

    /// <summary>vg13: gloves rated over 360 K, or a robotic hand.</summary>
    private bool HeatProof(EntityUid user)
    {
        if (_inventory.TryGetSlotEntity(user, "gloves", out var gloves)
            && _clothing.Get(gloves.Value)?.MaxHeatProtection is { } heat && heat > GloveHeatProtection)
            return true;
        if (!TryComp<VgBodyComponent>(user, out var body))
            return true; // vg13: anything but a human doesn't burn
        if (!TryComp<HandsComponent>(user, out var hands) || !_hands.TryGetHand((user, hands), hands.ActiveHandId, out var hand))
            return false;
        foreach (var limb in body.Limbs.Values)
        {
            if (limb.Grasp == hand.Value.Location && limb.IsUsable)
                return limb.IsRobotic;
        }
        return false;
    }

    /// <summary>vg13 attackby(), what SS14's fixture didn't take: the wrong light, a hit on a light that isn't broken,
    /// or something stuck into the empty socket. Wirecutters on an empty fixture are its construction.</summary>
    private void OnInteractUsing(Entity<VgLightFixtureComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var used = args.Used;
        var user = args.User;
        var fitting = Fitting(ent);
        var bulb = _fixtures.GetBulb(ent);

        if (TryRgb(ent, used, user, bulb))
        {
            args.Handled = true;
            return;
        }

        if (TryComp(used, out LightBulbComponent? item))
        {
            args.Handled = true;
            if (bulb != null)
                _vgPopup.Self(user, Loc.GetString("vg-light-fixture-already", ("fitting", fitting)), null);
            else if (TryComp(ent, out PoweredLightComponent? light) && item.Type != light.BulbType)
                _vgPopup.Self(user, Loc.GetString("vg-light-fixture-wrong-type", ("fitting", fitting)), null);
            return;
        }

        if (bulb != null)
        {
            if (!TryComp(bulb, out LightBulbComponent? comp) || comp.State == LightBulbState.Broken)
                return;
            args.Handled = true;
            Hit(ent, bulb.Value, used, user);
            return;
        }

        if (_tools.HasQuality(used, CuttingQuality))
            return;
        args.Handled = true;
        _vgPopup.Self(user, Loc.GetString("vg-light-fixture-stick", ("item", used)), null);
        if (HasPower(ent) && Conducts(used) && _random.Prob(0.75f))
            Shock(user, ent, _random.NextFloat(0.7f, 1f));
    }

    /// <summary>vg13: prob(1 + force × 5) of smashing the light; with a metal thing on a lit light, a 12% chance of a
    /// shock.</summary>
    private void Hit(Entity<VgLightFixtureComponent> ent, EntityUid bulb, EntityUid used, EntityUid user)
    {
        var force = TryComp(used, out MeleeWeaponComponent? melee) ? melee.Damage.GetTotal().Float() : 0f;
        if (!_random.Prob(Math.Min(1f, (1f + force * 5f) / 100f)))
        {
            _vgPopup.Self(user, Loc.GetString("vg-light-fixture-hit"), null);
            return;
        }
        _vgPopup.Visible(user, Loc.GetString("vg-light-fixture-smashed-others", ("user", user)),
            Loc.GetString("vg-light-fixture-smashed"), null);
        var lit = Lit(ent);
        _audio.PlayPvs(ent.Comp.SmashSound, ent, AudioParams.Default.WithVariation(0.125f));
        _bulbs.SetState(bulb, LightBulbState.Broken);
        if (lit && Conducts(used) && _random.Prob(0.12f))
            Shock(user, ent, 0.3f);
    }

    /// <summary>vg13 is_conductor(): metal things.</summary>
    private bool Conducts(EntityUid uid) =>
        TryComp(uid, out PhysicalCompositionComponent? comp) && comp.MaterialComposition.ContainsKey(Steel);

    /// <summary>vg13 electrocute_mob(user, area, src, siemens_coeff).</summary>
    private void Shock(EntityUid user, EntityUid fixture, float coefficient)
    {
        _electrocution.TryDoElectrocution(user, fixture, (int) MathF.Round(20 * coefficient), TimeSpan.FromSeconds(2), true, coefficient);
    }

    /// <summary>vg13 mounted frame: used on a wall or a full window next to you, from the floor.</summary>
    private void OnFrameAfterInteract(Entity<VgLightFrameItemComponent> ent, ref AfterInteractEvent args)
    {
        if (ent.Comp.Floor)
        {
            FloorAfterInteract(ent, ref args);
            return;
        }
        if (args.Handled || !args.CanReach || args.Target is not { } wall || !Mountable(wall))
            return;
        args.Handled = true;
        var user = args.User;
        _vgPopup.Self(user, Loc.GetString("vg-light-frame-begin", ("frame", ent.Owner), ("wall", wall)), null);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VgLightFrameMountDoAfterEvent(), ent, wall, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    /// <summary>vg13 floor_light_frame afterattack(): on a floor without a floor light, 3 seconds.</summary>
    private void FloorAfterInteract(Entity<VgLightFrameItemComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is { } target && !HasComp<MapGridComponent>(target))
            return;
        args.Handled = true;
        var user = args.User;
        var clicked = _transform.ToMapCoordinates(args.ClickLocation);
        if (!_maps.TryFindGridAt(clicked, out var grid, out var gridComp)
            || !_maps.TryGetTileRef(grid, gridComp, _transform.ToCoordinates(grid, clicked), out var tileRef) || tileRef.Tile.IsEmpty)
        {
            _vgPopup.Self(user, Loc.GetString("vg-light-floor-frame-floor-only", ("frame", ent.Owner)), null);
            return;
        }
        var coords = _maps.GridTileToLocal(grid, gridComp, tileRef.GridIndices);
        foreach (var uid in _lookup.GetEntitiesIntersecting(_transform.ToMapCoordinates(coords), LookupFlags.Static | LookupFlags.Sundries))
        {
            if (HasComp<VgFloorLightComponent>(uid))
            {
                _vgPopup.Self(user, Loc.GetString("vg-light-floor-frame-taken"), null);
                return;
            }
        }
        ent.Comp.PendingTile = coords;
        _vgPopup.Self(user, Loc.GetString("vg-light-floor-frame-begin", ("frame", ent.Owner)), null);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VgLightFrameMountDoAfterEvent(), ent, null, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private bool Mountable(EntityUid uid) =>
        EntityManager.ComponentFactory.TryGetRegistration("Wall", out var wall) && HasComp(uid, wall.Type)
        || _tags.HasTag(uid, WindowTag);

    private void OnFrameMounted(Entity<VgLightFrameItemComponent> ent, ref VgLightFrameMountDoAfterEvent args)
    {
        if (ent.Comp.Floor)
        {
            if (args.Handled || args.Cancelled || ent.Comp.PendingTile is not { } pending)
                return;
            args.Handled = true;
            Spawn(ent.Comp.Frame, pending);
            _vgPopup.Visible(args.User,
                Loc.GetString("vg-light-floor-frame-install-others", ("user", args.User), ("frame", ent.Owner)),
                Loc.GetString("vg-light-floor-frame-install", ("frame", ent.Owner)), null);
            QueueDel(ent);
            return;
        }
        if (args.Handled || args.Cancelled || args.Target is not { } wall)
            return;
        args.Handled = true;
        var user = args.User;
        var userXform = Transform(user);
        if (userXform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return;
        var tile = _maps.TileIndicesFor(grid, gridComp, userXform.Coordinates);
        var wallTile = _maps.TileIndicesFor(grid, gridComp, Transform(wall).Coordinates);
        var delta = wallTile - tile;
        if (delta == Vector2i.Zero || Math.Abs(delta.X) + Math.Abs(delta.Y) != 1)
            return;

        // vg13: the frame takes the user's dir, the wall it hangs on.
        var dir = new Vector2(delta.X, delta.Y).GetDir();
        var frame = Spawn(ent.Comp.Frame, _maps.GridTileToLocal(grid, gridComp, tile));
        _transform.SetLocalRotation(frame, dir.ToAngle());
        _vgPopup.Visible(user,
            Loc.GetString("vg-light-frame-attach-others", ("user", user), ("frame", ent.Owner), ("wall", wall)),
            Loc.GetString("vg-light-frame-attach", ("frame", ent.Owner), ("wall", wall)), null);
        QueueDel(ent);
    }
}
