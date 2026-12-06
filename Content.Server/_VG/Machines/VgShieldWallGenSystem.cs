using Content.Server.Power.Components;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Construction.Components;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._VG.Machines;

/// <summary>vg13 shield wall generators and their walls. See <see cref="VgShieldWallGenComponent"/>.</summary>
public sealed class VgShieldWallGenSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 machinery tick.</summary>
    private const float TickTime = 2f;

    /// <summary>vg13 setup_field: looks this many tiles out for another generator.</summary>
    private const int Range = 10;

    private static readonly Direction[] Cardinals = { Direction.North, Direction.South, Direction.East, Direction.West };

    private float _accumulator;

    /// <summary>Each projectile's one roll to pass a wall, by projectile.</summary>
    private readonly Dictionary<(EntityUid Wall, EntityUid Projectile), bool> _passes = new();

    private readonly HashSet<EntityUid> _found = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgShieldWallGenComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgShieldWallGenComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgShieldWallGenComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgShieldWallGenComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
        SubscribeLocalEvent<VgShieldWallGenComponent, ProjectileReflectAttemptEvent>(OnGenShot);
        SubscribeLocalEvent<VgShieldWallGenComponent, ComponentShutdown>((uid, comp, _) => Cleanup(comp));
        SubscribeLocalEvent<VgShieldWallComponent, PreventCollideEvent>(OnWallPreventCollide);
        SubscribeLocalEvent<VgShieldWallComponent, ProjectileReflectAttemptEvent>(OnWallShot);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < TickTime)
            return;
        _accumulator -= TickTime;

        var gens = EntityQueryEnumerator<VgShieldWallGenComponent>();
        while (gens.MoveNext(out var uid, out var gen))
        {
            Process((uid, gen));
        }

        var walls = EntityQueryEnumerator<VgShieldWallComponent>();
        while (walls.MoveNext(out var uid, out var wall))
        {
            ProcessWall(uid, wall);
        }

        _passes.Clear();
    }

    /// <summary>vg13 power(): bank what the cable delivered, ask for a random load for next tick, burn the upkeep.</summary>
    private void UpdatePower(Entity<VgShieldWallGenComponent> ent)
    {
        var gen = ent.Comp;
        if (!Transform(ent).Anchored)
        {
            gen.Powered = false;
            return;
        }

        if (TryComp<PowerConsumerComponent>(ent, out var consumer) && consumer.NeedsNet)
        {
            gen.StoredPower += gen.ShieldLoad * Satisfaction(consumer);
            gen.ShieldLoad = _random.Next((int) gen.Consumption, (int) gen.Consumption * 4 + 1);
            consumer.DrawRate = gen.ShieldLoad;
        }

        if (gen.StoredPower >= gen.Consumption)
        {
            gen.StoredPower = Math.Clamp(gen.StoredPower - gen.Consumption, 0f, gen.MaxStoredPower);
            gen.Powered = true;
        }
        else
        {
            gen.Powered = false;
        }
        gen.ShieldLoad = Math.Clamp(gen.ShieldLoad, 0f, gen.MaxShieldLoad);
    }

    private static float Satisfaction(PowerConsumerComponent consumer)
    {
        return consumer.DrawRate > 0f ? Math.Clamp(consumer.ReceivedPower / consumer.DrawRate, 0f, 1f) : 0f;
    }

    /// <summary>vg13 shieldwallgen/process().</summary>
    private void Process(Entity<VgShieldWallGenComponent> ent)
    {
        var gen = ent.Comp;
        UpdatePower(ent);

        if (gen.Active && !gen.FieldUp && gen.Powered)
        {
            if (!Transform(ent).Anchored)
            {
                gen.Active = false;
                UpdateIcon(ent);
                return;
            }

            foreach (var dir in Cardinals)
            {
                SetupField(ent, dir);
            }
            gen.FieldUp = true;
        }

        if (!gen.Powered && gen.Active)
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-shieldwallgen-no-power", ("gen", ent.Owner)), null, null);
            gen.Active = false;
            gen.FieldUp = false;
            UpdateIcon(ent);
            Cleanup(gen);
        }
    }

    /// <summary>vg13 shieldwall/process(): a wall whose generators are gone or off falls; otherwise it drains one.</summary>
    private void ProcessWall(EntityUid uid, VgShieldWallComponent wall)
    {
        if (!TryComp<VgShieldWallGenComponent>(wall.Primary, out var primary) ||
            !TryComp<VgShieldWallGenComponent>(wall.Secondary, out var secondary) ||
            !primary.Active || !secondary.Active)
        {
            QueueDel(uid);
            return;
        }

        if (_random.Prob(0.5f))
            primary.StoredPower -= 10f;
        else
            secondary.StoredPower -= 10f;
    }

    /// <summary>
    ///     vg13 setup_field(): find the first generator up to ten tiles out; if it's on, take over the walls between
    ///     the two and fill the gap up to any wall already standing.
    /// </summary>
    private void SetupField(Entity<VgShieldWallGenComponent> ent, Direction dir)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var start = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var step = dir.ToIntVec();
        Entity<VgShieldWallGenComponent>? other = null;
        var steps = 0;
        for (var dist = 1; dist <= Range; dist++)
        {
            var tile = start + step * dist;
            if (GenOn(gridUid, tile) is not { } found)
                continue;
            if (!found.Comp.Active)
                return;
            other = found;
            steps = dist - 1;
            Cleanup(found.Comp, dir.GetOpposite());
            break;
        }

        if (other is not { } partner)
            return;

        // vg13 points the wall sprite across the gap.
        var wallDir = dir is Direction.North or Direction.South ? Direction.West : Direction.North;
        var list = ent.Comp.Shields.GetOrNew(dir);
        for (var dist = 1; dist <= steps; dist++)
        {
            var tile = start + step * dist;
            if (HasWall(gridUid, grid, tile))
                break;
            var wallUid = Spawn(ent.Comp.WallPrototype, _map.GridTileToLocal(gridUid, grid, tile));
            _xform.SetLocalRotation(wallUid, wallDir.ToAngle());
            var wall = EnsureComp<VgShieldWallComponent>(wallUid);
            wall.Primary = ent;
            wall.Secondary = partner;
            list.Add(wallUid);
        }
    }

    private Entity<VgShieldWallGenComponent>? GenOn(EntityUid gridUid, Vector2i tile)
    {
        _found.Clear();
        _lookup.GetLocalEntitiesIntersecting(gridUid, tile, _found, flags: LookupFlags.Uncontained);
        foreach (var uid in _found)
        {
            if (TryComp<VgShieldWallGenComponent>(uid, out var gen))
                return (uid, gen);
        }
        return null;
    }

    private bool HasWall(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<VgShieldWallComponent>(uid))
                return true;
        }
        return false;
    }

    /// <summary>vg13 cleanup(): take down this generator's walls in the given direction, or all of them.</summary>
    private void Cleanup(VgShieldWallGenComponent gen, Direction? only = null)
    {
        foreach (var (dir, walls) in gen.Shields)
        {
            if (only != null && dir != only)
                continue;
            // At once, as vg13's qdel: the partner rebuilding the field this tick must not find the old walls.
            foreach (var wall in walls)
            {
                if (!TerminatingOrDeleted(wall))
                    Del(wall);
            }
            walls.Clear();
        }
    }

    /// <summary>vg13 attack_hand(): switch it on or off, if it's wrenched down, unlocked and charged.</summary>
    public bool TryToggle(Entity<VgShieldWallGenComponent> ent, EntityUid user)
    {
        var gen = ent.Comp;
        if (!Transform(ent).Anchored)
        {
            _vgPopup.Self(user, Loc.GetString("vg-shieldwallgen-not-secured"), null);
            return false;
        }
        if (gen.Locked)
        {
            _vgPopup.Self(user, Loc.GetString("vg-shieldwallgen-locked"), null);
            return false;
        }
        if (!gen.Powered)
        {
            _vgPopup.Self(user, Loc.GetString("vg-shieldwallgen-status-flash", ("status", FormattedMessage.RemoveMarkupPermissive(StatusText(ent)))), null);
            return false;
        }

        gen.Active = !gen.Active;
        if (gen.Active)
        {
            _vgPopup.Visible(user, Loc.GetString("vg-shieldwallgen-on-others", ("user", user)),
                Loc.GetString("vg-shieldwallgen-on-self"), null, PopupType.Medium);
        }
        else
        {
            gen.FieldUp = false;
            _vgPopup.Visible(user, Loc.GetString("vg-shieldwallgen-off-others", ("user", user)),
                Loc.GetString("vg-shieldwallgen-off-self"), null, PopupType.Medium);
            Cleanup(gen);
        }
        UpdateIcon(ent);
        return true;
    }

    private void UpdateIcon(Entity<VgShieldWallGenComponent> ent)
    {
        _appearance.SetData(ent, VgShieldWallGenVisuals.Active, ent.Comp.Active);
    }

    private void OnActivate(Entity<VgShieldWallGenComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        TryToggle(ent, args.User);
    }

    /// <summary>vg13 attackby(): an ID or PDA locks or unlocks the controls for whoever has the access.</summary>
    private void OnInteractUsing(Entity<VgShieldWallGenComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<IdCardComponent>(args.Used) && !HasComp<PdaComponent>(args.Used))
            return;
        args.Handled = true;

        if (!_access.IsAllowed(args.User, ent))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-shieldwallgen-denied"), null);
            return;
        }

        ent.Comp.Locked = !ent.Comp.Locked;
        _vgPopup.Self(args.User, Loc.GetString(ent.Comp.Locked ? "vg-shieldwallgen-now-locked" : "vg-shieldwallgen-now-unlocked"),
            null, PopupType.Medium);
    }

    private void OnUnanchorAttempt(Entity<VgShieldWallGenComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (!ent.Comp.Active)
            return;
        _vgPopup.Self(args.User, Loc.GetString("vg-shieldwallgen-turn-off-first"), null);
        args.Cancel();
    }

    /// <summary>vg13 get_status_text().</summary>
    public string StatusText(Entity<VgShieldWallGenComponent> ent)
    {
        if (!Transform(ent).Anchored)
            return Loc.GetString("vg-shieldwallgen-status-unsecured");
        if (!TryComp<PowerConsumerComponent>(ent, out var consumer) || !consumer.NeedsNet)
            return Loc.GetString("vg-shieldwallgen-status-unconnected");

        var gen = ent.Comp;
        var charge = Loc.GetString("vg-shieldwallgen-status-charge",
            ("percent", (int) Math.Round(gen.StoredPower / gen.MaxStoredPower * 100f)),
            ("ok", gen.StoredPower >= gen.Consumption ? "yes" : "no"));
        var satisfaction = Satisfaction(consumer);
        var charging = satisfaction > 0f
            ? Loc.GetString("vg-shieldwallgen-status-charging", ("percent", (int) Math.Round(satisfaction * 100f)))
            : Loc.GetString("vg-shieldwallgen-status-not-charging");
        return $"{charge} {charging}";
    }

    private void OnExamined(Entity<VgShieldWallGenComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(StatusText(ent));
    }

    /// <summary>vg13 shieldwallgen/bullet_act(): a shot drains the generator.</summary>
    private void OnGenShot(Entity<VgShieldWallGenComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        ent.Comp.StoredPower -= (float) args.Component.Damage.GetTotal();
    }

    /// <summary>vg13 shieldwall/get_damaged(): the wall absorbs a shot and one of its generators pays for it.</summary>
    private void OnWallShot(Entity<VgShieldWallComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        var gen = _random.Prob(0.5f) ? ent.Comp.Primary : ent.Comp.Secondary;
        _vgPopup.Visible(ent, Loc.GetString("vg-shieldwall-absorbs", ("wall", ent.Owner)), null, null);
        if (TryComp<VgShieldWallGenComponent>(gen, out var comp))
            comp.StoredPower -= (float) args.Component.Damage.GetTotal() * comp.DamageMultiplier;
    }

    /// <summary>vg13 shieldwall/Cross(): a projectile has a 10% chance to pass; nothing else does.</summary>
    private void OnWallPreventCollide(Entity<VgShieldWallComponent> ent, ref PreventCollideEvent args)
    {
        if (!HasComp<ProjectileComponent>(args.OtherEntity))
            return;
        var key = (ent.Owner, args.OtherEntity);
        if (!_passes.TryGetValue(key, out var pass))
        {
            pass = _random.Prob(ent.Comp.ProjectilePassChance);
            _passes[key] = pass;
        }
        if (pass)
            args.Cancelled = true;
    }
}
