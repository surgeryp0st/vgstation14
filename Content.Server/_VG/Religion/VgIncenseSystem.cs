using Content.Server._VG.Cleaning;
using Content.Server._VG.Fire;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Religion;
using Content.Shared._VG.Slip;
using Content.Shared.Atmos;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Temperature;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Religion;

/// <summary>
///     vg13 incense (code/game/objects/items/incense.dm). A lit stick burns for 1200, losing 5 every 5 s (3 in a
///     thurible); while it lies on the floor, is held, or swings in a thurible that is, it touches off a small flame on
///     its tile and breathes half a unit of its fragrance into every living thing that breathes in the same air within
///     7 tiles (not through a gas mask, a sterile mask or internals), then leaves ash. The oil container takes a
///     fragrance from a flower blended into it and gives it to sticks dipped in it; the thurible lights the stick in it.
/// </summary>
public sealed class VgIncenseSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private VgFireSmokeSystem _fireSmoke = default!;
    [Dependency] private VgFloorSystem _floor = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly TimeSpan BurnInterval = TimeSpan.FromSeconds(5);
    private const int Range = 7;
    private const float Dose = 0.5f;
    private const float FlameTemperature = 700; // TEMPERATURE_FLAME
    private static readonly RespiratorComponent StandInRespirator = new();
    private static readonly string[] FaceSlots = { "mask", "eyes", "head" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgIncenseStickComponent, MapInitEvent>(OnStickMapInit);
        SubscribeLocalEvent<VgIncenseStickComponent, ExaminedEvent>(OnStickExamined);
        SubscribeLocalEvent<VgIncenseStickComponent, UseInHandEvent>(OnStickUseInHand);
        SubscribeLocalEvent<VgIncenseStickComponent, InteractUsingEvent>(OnStickInteractUsing);
        SubscribeLocalEvent<VgIncenseStickComponent, AfterInteractEvent>(OnStickAfterInteract);
        SubscribeLocalEvent<VgIncenseStickComponent, IsHotEvent>((_, comp, args) => args.IsHot |= comp.Lit);

        SubscribeLocalEvent<VgIncenseOilboxComponent, ExaminedEvent>(OnOilboxExamined);
        SubscribeLocalEvent<VgIncenseOilboxComponent, InteractUsingEvent>(OnOilboxInteractUsing);

        SubscribeLocalEvent<VgIncenseBoxComponent, MapInitEvent>(OnBoxMapInit);
        SubscribeLocalEvent<VgIncenseBoxComponent, EntInsertedIntoContainerMessage>((uid, comp, _) => UpdateBox((uid, comp)));
        SubscribeLocalEvent<VgIncenseBoxComponent, EntRemovedFromContainerMessage>((uid, comp, _) => UpdateBox((uid, comp)));

        SubscribeLocalEvent<VgThuribleComponent, ExaminedEvent>(OnThuribleExamined);
        SubscribeLocalEvent<VgThuribleComponent, UseInHandEvent>(OnThuribleUseInHand);
        SubscribeLocalEvent<VgThuribleComponent, InteractUsingEvent>(OnThuribleInteractUsing);
    }

    #region Stick

    private void OnStickMapInit(Entity<VgIncenseStickComponent> ent, ref MapInitEvent args)
    {
        UpdateStick(ent);
    }

    private void OnStickExamined(Entity<VgIncenseStickComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Lit ? "vg-incense-examine-lit" : "vg-incense-examine-unlit", ("item", ent.Owner)));
        args.PushMarkup(Smells(ent.Comp.Fragrance) is { } adjective
            ? Loc.GetString("vg-incense-examine-smells", ("adjective", adjective))
            : Loc.GetString("vg-incense-examine-unscented"));
    }

    /// <summary>vg13 attack_self(): putting the ember out.</summary>
    private void OnStickUseInHand(Entity<VgIncenseStickComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !ent.Comp.Lit)
            return;

        args.Handled = true;
        var text = Loc.GetString("vg-incense-put-out", ("user", args.User), ("item", ent.Owner));
        _vgPopup.Visible(args.User, text, text, null);
        Extinguish(ent);
    }

    /// <summary>vg13 attackby(): lit with anything hot.</summary>
    private void OnStickInteractUsing(Entity<VgIncenseStickComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsHot(args.Used))
            return;

        args.Handled = true;
        if (!CanLight(ent, args.User))
            return;

        var text = Loc.GetString("vg-incense-light", ("user", args.User), ("item", ent.Owner), ("tool", args.Used));
        _vgPopup.Visible(args.User, text, text, null);
        Light(ent);
    }

    /// <summary>vg13 afterattack(): a lit stick dipped in water fizzles out.</summary>
    private void OnStickAfterInteract(Entity<VgIncenseStickComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target
            || !_solutions.TryGetDrainableSolution(target, out _, out var solution))
            return;

        args.Handled = true;
        if (solution.Volume <= 0)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-incense-container-empty", ("target", target)), null);
            return;
        }

        if (ent.Comp.Lit && solution.ContainsPrototype("Water"))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-incense-fizzles", ("item", ent.Owner), ("target", target)), null);
            Extinguish(ent);
        }
    }

    private bool CanLight(Entity<VgIncenseStickComponent> ent, EntityUid user)
    {
        if (ent.Comp.Lit)
        {
            _vgPopup.Self(user, Loc.GetString("vg-incense-already-lit", ("item", ent.Owner)), null);
            return false;
        }

        if (_timing.CurTime < ent.Comp.RelightAt)
        {
            _vgPopup.Self(user, Loc.GetString("vg-incense-recently-out"), null);
            return false;
        }

        return true;
    }

    /// <summary>vg13 burn().</summary>
    public void Light(Entity<VgIncenseStickComponent> ent)
    {
        if (ent.Comp.Lit || _timing.CurTime < ent.Comp.RelightAt)
            return;

        ent.Comp.Lit = true;
        ent.Comp.NextBurn = _timing.CurTime + BurnInterval;
        UpdateStick(ent);
    }

    /// <summary>vg13 exting().</summary>
    public void Extinguish(Entity<VgIncenseStickComponent> ent)
    {
        if (!ent.Comp.Lit)
            return;

        ent.Comp.Lit = false;
        ent.Comp.Breathed.Clear();
        // The burn loop only ends at its next tick, and the stick can't be lit again until then.
        ent.Comp.RelightAt = ent.Comp.NextBurn;
        UpdateStick(ent);
    }

    public void SetFragrance(Entity<VgIncenseStickComponent> ent, ProtoId<VgFragrancePrototype>? fragrance)
    {
        ent.Comp.Fragrance = fragrance;
        UpdateStick(ent);
    }

    private void UpdateStick(Entity<VgIncenseStickComponent> ent)
    {
        var length = (int) MathF.Round((ent.Comp.MaxCombustible - ent.Comp.Combustible) / 260, MidpointRounding.ToZero);
        length = Math.Clamp(length, 0, 4);
        _appearance.SetData(ent, VgIncenseVisuals.State, $"incensestick_{length}{(ent.Comp.Lit ? "_lit" : "")}");
        _appearance.SetData(ent, VgIncenseVisuals.Fragrance, ent.Comp.Fragrance?.Id ?? string.Empty);
        _item.SetHeldPrefix(ent, ent.Comp.Lit ? "incensestick_lit" : "incensestick");
        _light.SetEnabled(ent, ent.Comp.Lit);
        if (_container.TryGetContainingContainer(ent.Owner, out var container) && TryComp<VgThuribleComponent>(container.Owner, out var thurible))
            UpdateThurible((container.Owner, thurible));
    }

    private string? Smells(ProtoId<VgFragrancePrototype>? fragrance)
    {
        return fragrance is { } id && _proto.TryIndex(id, out var proto) && proto.Adjective is { } adjective
            ? Loc.GetString(adjective)
            : null;
    }

    #endregion

    #region Oil container

    private void OnOilboxExamined(Entity<VgIncenseOilboxComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Smells(ent.Comp.Fragrance) is { } adjective
            ? Loc.GetString("vg-incense-oilbox-smells", ("adjective", adjective))
            : Loc.GetString("vg-incense-oilbox-unscented"));
    }

    private void OnOilboxInteractUsing(Entity<VgIncenseOilboxComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<VgIncenseStickComponent>(args.Used, out var stick))
        {
            args.Handled = true;
            if (ent.Comp.Fragrance == null)
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-incense-oilbox-empty"), null);
                return;
            }

            if (stick.Fragrance == ent.Comp.Fragrance)
                return;

            SetFragrance((args.Used, stick), ent.Comp.Fragrance);
            _vgPopup.Self(args.User, Loc.GetString("vg-incense-oilbox-dip", ("adjective", Smells(ent.Comp.Fragrance) ?? string.Empty)), null);
            return;
        }

        if (CompOrNull<VgGrownComponent>(args.Used)?.Fragrance is not { } fragrance)
            return;

        args.Handled = true;
        ent.Comp.Fragrance = _proto.HasIndex<VgFragrancePrototype>(fragrance) ? fragrance : null;
        _vgPopup.Self(args.User, Loc.GetString("vg-incense-oilbox-blend", ("item", args.Used), ("adjective", Smells(ent.Comp.Fragrance) ?? string.Empty)), null);
        QueueDel(args.Used);
    }

    #endregion

    #region Box

    private void OnBoxMapInit(Entity<VgIncenseBoxComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Fragrance is { } fragrance && _container.TryGetContainer(ent, "storagebase", out var container))
        {
            foreach (var stick in container.ContainedEntities)
            {
                if (TryComp<VgIncenseStickComponent>(stick, out var comp))
                    SetFragrance((stick, comp), fragrance);
            }
        }

        UpdateBox(ent);
    }

    /// <summary>vg13 update_icon(): incensebox_0 empty, else one more level every 4 sticks, up to 4.</summary>
    private void UpdateBox(Entity<VgIncenseBoxComponent> ent)
    {
        if (TerminatingOrDeleted(ent))
            return;

        var count = _container.TryGetContainer(ent, "storagebase", out var container) ? container.ContainedEntities.Count : 0;
        var level = count > 0 ? Math.Min(4, 1 + count / 4) : 0;
        _appearance.SetData(ent, VgIncenseVisuals.State, $"incensebox_{level}");
    }

    #endregion

    #region Thurible

    private EntityUid? Incense(EntityUid thurible)
    {
        return _container.TryGetContainer(thurible, VgThuribleComponent.Slot, out var slot) && slot.ContainedEntities.Count > 0
            ? slot.ContainedEntities[0]
            : null;
    }

    private void OnThuribleExamined(Entity<VgThuribleComponent> ent, ref ExaminedEvent args)
    {
        if (Incense(ent) is { } incense && TryComp<VgIncenseStickComponent>(incense, out var stick) && stick.Lit)
            args.PushMarkup(Loc.GetString("vg-thurible-wafts", ("adjective", Smells(stick.Fragrance) ?? string.Empty)));
    }

    /// <summary>vg13 thurible attack_self(): the stick comes out put out, or the built-in lighter lights it.</summary>
    private void OnThuribleUseInHand(Entity<VgThuribleComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (Incense(ent) is not { } incense || !TryComp<VgIncenseStickComponent>(incense, out var stick))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-thurible-empty"), null);
            return;
        }

        if (stick.Lit)
        {
            Extinguish((incense, stick));
            var text = Loc.GetString("vg-thurible-put-out", ("user", args.User), ("item", incense), ("thurible", ent.Owner));
            _vgPopup.Visible(args.User, text, text, null);
            _hands.PickupOrDrop(args.User, incense);
            UpdateThurible(ent);
            return;
        }

        if (_timing.CurTime < stick.RelightAt)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-incense-recently-out"), null);
            return;
        }

        _vgPopup.Self(args.User, Loc.GetString("vg-thurible-light", ("item", incense)), null);
        Light((incense, stick));
    }

    private void OnThuribleInteractUsing(Entity<VgThuribleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<VgIncenseStickComponent>(args.Used))
        {
            args.Handled = true;
            if (Incense(ent) != null)
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-thurible-full"), null);
                return;
            }

            var slot = _container.EnsureContainer<ContainerSlot>(ent, VgThuribleComponent.Slot);
            _container.Insert(args.Used, slot);
            UpdateThurible(ent);
            return;
        }

        if (Incense(ent) is { } incense && TryComp<VgIncenseStickComponent>(incense, out var stick) && IsHot(args.Used))
        {
            args.Handled = true;
            if (stick.Lit || _timing.CurTime < stick.RelightAt)
                return;

            var text = Loc.GetString("vg-thurible-light-with", ("user", args.User), ("item", incense), ("thurible", ent.Owner), ("tool", args.Used));
            _vgPopup.Visible(args.User, text, text, null);
            Light((incense, stick));
        }
    }

    private void UpdateThurible(Entity<VgThuribleComponent> ent)
    {
        var lit = Incense(ent) is { } incense && CompOrNull<VgIncenseStickComponent>(incense)?.Lit == true;
        _appearance.SetData(ent, VgIncenseVisuals.State, lit ? "thurible_lit" : "thurible");
        _item.SetHeldPrefix(ent, lit ? "thurible_lit" : "thurible");
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgIncenseStickComponent>();
        while (query.MoveNext(out var uid, out var stick))
        {
            if (!stick.Lit || now < stick.NextBurn)
                continue;

            stick.NextBurn += BurnInterval;
            Burn((uid, stick));
        }
    }

    /// <summary>One turn of vg13 burn()'s loop.</summary>
    private void Burn(Entity<VgIncenseStickComponent> ent)
    {
        var (uid, stick) = ent;
        var holder = _container.TryGetContainingContainer(uid, out var container) ? container.Owner : (EntityUid?) null;
        var inThurible = holder != null && HasComp<VgThuribleComponent>(holder);
        stick.Combustible -= inThurible ? 3 : 5;

        if (Exposed(uid, inThurible ? holder : null) && _transform.GetGrid(uid) is { } grid && TryComp<MapGridComponent>(grid, out var gridComp))
        {
            var tile = _transform.GetGridTilePositionOrDefault(uid, gridComp);
            _atmos.HotspotExpose(grid, tile, FlameTemperature, 25, uid, soh: true);
            if (HasAir(grid, tile))
            {
                OnDisperse(stick.Fragrance, (grid, gridComp), tile);
                if (stick.Fragrance is { } fragrance)
                {
                    foreach (var breather in Breathers((grid, gridComp), tile))
                    {
                        if (!TryComp<BloodstreamComponent>(breather, out var bloodstream))
                            continue;

                        _bloodstream.TryAddToBloodstream((breather, bloodstream), new Solution(fragrance.Id, FixedPoint2.New(Dose)));
                        if (stick.Breathed.Add(breather))
                        {
                            var adjective = Smells(fragrance);
                            _vgPopup.Self(breather, adjective == null
                                ? Loc.GetString("vg-incense-fills-air-unscented")
                                : Loc.GetString("vg-incense-fills-air", ("adjective", adjective)), null);
                        }
                    }
                }
            }
        }

        UpdateStick(ent);
        if (stick.Combustible > 0)
            return;

        Extinguish(ent);
        Spawn("Ash", _transform.GetMapCoordinates(uid));
        var thurible = inThurible ? holder : null;
        QueueDel(uid);
        if (thurible != null && TryComp<VgThuribleComponent>(thurible, out var thuribleComp))
        {
            _container.TryGetContainer(thurible.Value, VgThuribleComponent.Slot, out var slot);
            if (slot != null)
                _container.Remove(uid, slot);
            UpdateThurible((thurible.Value, thuribleComp));
        }
    }

    /// <summary>
    ///     vg13: "are we on a turf? or held by a mob that's on a turf? or in a thurible (that's on the ground or held
    ///     by a mob?)"
    /// </summary>
    private bool Exposed(EntityUid stick, EntityUid? thurible)
    {
        var outer = thurible ?? stick;
        var xform = Transform(outer);
        if (xform.GridUid is { } grid && xform.ParentUid == grid)
            return true;

        // Held (in a hand container) by a mob standing on the grid.
        if (!_container.TryGetContainingContainer(outer, out var container) || !HasComp<MobStateComponent>(container.Owner)
            || !_hands.IsHolding(container.Owner, outer))
            return false;

        var mobXform = Transform(container.Owner);
        return mobXform.GridUid is { } mobGrid && mobXform.ParentUid == mobGrid;
    }

    /// <summary>vg13 OnDisperse(): airy incense dries the wet floors within 2 tiles, dense incense puffs smoke.</summary>
    private void OnDisperse(ProtoId<VgFragrancePrototype>? fragrance, Entity<MapGridComponent> grid, Vector2i tile)
    {
        switch (fragrance?.Id)
        {
            case "vaporsacs":
                for (var x = -2; x <= 2; x++)
                {
                    for (var y = -2; y <= 2; y++)
                    {
                        if (_map.TryGetTileRef(grid, grid.Comp, tile + new Vector2i(x, y), out var tileRef))
                            _floor.Dry(tileRef, VgSlipKind.Lube);
                    }
                }
                break;
            case "grasses":
                var coords = _map.GridTileToLocal(grid, grid.Comp, tile);
                _fireSmoke.Smoke(coords, 1);
                _fireSmoke.Smoke(coords, 1);
                break;
        }
    }

    /// <summary>
    ///     vg13: every carbon or animal in the stick's air zone within 7 tiles that breathes it: not a species that
    ///     doesn't breathe, nothing smoke-proof on the face or head, internals off.
    /// </summary>
    private IEnumerable<EntityUid> Breathers(Entity<MapGridComponent> grid, Vector2i origin)
    {
        var zone = Zone(grid, origin);
        var center = _map.GridTileToLocal(grid, grid.Comp, origin);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(center, Range + 0.5f))
        {
            var uid = mob.Owner;
            var xform = Transform(uid);
            if (xform.GridUid != grid.Owner || !zone.Contains(_map.TileIndicesFor(grid, grid.Comp, xform.Coordinates))
                || HasComp<BorgChassisComponent>(uid))
                continue;

            if (HasComp<VgBodyComponent>(uid))
            {
                if (!HasComp<VgBreathingComponent>(uid) || SmokeProof(uid))
                    continue;

                var inhale = new InhaleLocationEvent(null, CompOrNull<RespiratorComponent>(uid) ?? StandInRespirator);
                RaiseLocalEvent(uid, ref inhale);
                if (inhale.Gas != null)
                    continue;
            }

            yield return uid;
        }
    }

    private bool SmokeProof(EntityUid uid)
    {
        foreach (var slot in FaceSlots)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out var worn) && HasComp<VgBlocksGasSmokeComponent>(worn))
                return true;
        }

        return false;
    }

    /// <summary>The tiles air can reach from <paramref name="origin"/> within 7 tiles: vg13's zone, cut to range.</summary>
    private HashSet<Vector2i> Zone(Entity<MapGridComponent> grid, Vector2i origin)
    {
        var zone = new HashSet<Vector2i> { origin };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(origin);
        while (queue.TryDequeue(out var tile))
        {
            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                var dir = (AtmosDirection) (1 << i);
                var next = tile.Offset(dir);
                if (Math.Max(Math.Abs(next.X - origin.X), Math.Abs(next.Y - origin.Y)) > Range || zone.Contains(next))
                    continue;

                if (_atmos.IsTileAirBlockedCached(grid.Owner, tile, dir) || _atmos.IsTileAirBlockedCached(grid.Owner, next, dir.GetOpposite())
                    || !HasAir(grid, next))
                    continue;

                zone.Add(next);
                queue.Enqueue(next);
            }
        }

        return zone;
    }

    /// <summary>vg13 location.zone: a simulated turf with air on it, not space.</summary>
    private bool HasAir(EntityUid grid, Vector2i tile)
    {
        return _atmos.GetTileMixture(grid, Transform(grid).MapUid, tile) is { TotalMoles: > 0.1f };
    }

    private bool IsHot(EntityUid uid)
    {
        var hot = new IsHotEvent();
        RaiseLocalEvent(uid, hot);
        return hot.IsHot;
    }
}
