using System.Numerics;
using Content.Server.Popups;
using Content.Shared._VG.Kitchen;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Placeable;
using Content.Shared.Popups;
using Content.Shared.Destructible;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 kitchen.dm /obj/item/weapon/tray: carrying things on a tray, and the mess when it goes wrong.</summary>
public sealed class VgServingTraySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly SoundSpecifier HitSound = new SoundCollectionSpecifier("TrayHit", AudioParams.Default.WithVolume(-6f));
    private static readonly SoundSpecifier BashSound = new SoundPathSpecifier("/Audio/_VG/Effects/shieldbash.ogg");
    private static readonly ProtoId<TagPrototype> RollingPin = "RollingPin";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgServingTrayComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgServingTrayComponent, DroppedEvent>(OnDropped);
        SubscribeLocalEvent<VgServingTrayComponent, LandEvent>(OnLand);
        SubscribeLocalEvent<VgServingTrayComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<VgServingTrayComponent, DestructionEventArgs>(OnDestruction);
    }

    /// <summary>vg13 get_trayweight(): 0 for anything bigger than normal.</summary>
    public int Weight(EntityUid item)
    {
        if (!TryComp<ItemComponent>(item, out var comp))
            return 0;
        return comp.Size.Id switch
        {
            "Tiny" => 1,
            "Small" => 3,
            "Normal" => 5,
            _ => 0,
        };
    }

    /// <summary>What's riding on the tray.</summary>
    public List<EntityUid> Carried(EntityUid tray)
    {
        var list = new List<EntityUid>();
        var children = Transform(tray).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<ItemComponent>(child))
                list.Add(child);
        }
        return list;
    }

    /// <summary>vg13 calc_carry().</summary>
    public int Carry(EntityUid tray)
    {
        var total = 0;
        foreach (var item in Carried(tray))
        {
            var weight = Weight(item);
            total += weight == 0 ? int.MaxValue / 2 : weight;
        }
        return total;
    }

    /// <summary>vg13 attackby(): the rolling-pin bash, or putting it on the tray where it was clicked.</summary>
    private void OnInteractUsing(Entity<VgServingTrayComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var used = args.Used;
        var user = args.User;
        args.Handled = true;

        if (_tag.HasTag(used, RollingPin))
        {
            if (_timing.CurTime < ent.Comp.NextBash)
                return;
            ent.Comp.NextBash = _timing.CurTime + TimeSpan.FromSeconds(2.5);
            _popup.PopupEntity(Loc.GetString("vg-tray-bash", ("user", user), ("tray", ent.Owner), ("pin", used)), user, PopupType.MediumCaution);
            _audio.PlayPvs(BashSound, user);
            return;
        }

        var weight = Weight(used);
        if (weight == 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-tray-too-heavy", ("item", used)), ent, user);
            return;
        }

        if (weight + Carry(ent) > ent.Comp.MaxCarry)
        {
            _popup.PopupEntity(Loc.GetString("vg-tray-too-much"), ent, user);
            return;
        }

        if (used == ent.Owner || HasComp<VgServingTrayComponent>(used) || HasComp<MobStateComponent>(used) ||
            TryComp<ClothingComponent>(used, out var clothing) &&
            (clothing.Slots & (SlotFlags.INNERCLOTHING | SlotFlags.OUTERCLOTHING)) != 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-tray-bad-idea"), ent, user);
            return;
        }

        if (!_hands.TryDrop(user, used))
            return;

        // vg13 setPixelOffsetsFromParams(): where it was clicked, kept on the tray.
        var local = Vector2.Zero;
        if (args.ClickLocation.IsValid(EntityManager))
        {
            var map = _transform.ToMapCoordinates(args.ClickLocation);
            local = Vector2.Transform(map.Position, _transform.GetInvWorldMatrix(ent));
            local = Vector2.Clamp(local, new Vector2(-0.4f), new Vector2(0.4f));
        }

        _transform.SetCoordinates(used, new EntityCoordinates(ent, local));
        _transform.SetLocalRotation(used, Angle.Zero);
    }

    /// <summary>vg13 dropped(): set down anywhere but a table, it all goes everywhere (checked once it's landed).</summary>
    private void OnDropped(Entity<VgServingTrayComponent> ent, ref DroppedEvent args)
    {
        ent.Comp.CheckDrop = _timing.CurTime;
    }

    /// <summary>vg13 throw_impact().</summary>
    private void OnLand(Entity<VgServingTrayComponent> ent, ref LandEvent args)
    {
        ent.Comp.CheckDrop = null;
        Whoops(ent);
    }

    /// <summary>vg13 attack(): "Drop all the things. All of them."</summary>
    private void OnMeleeHit(Entity<VgServingTrayComponent> ent, ref MeleeHitEvent args)
    {
        foreach (var hit in args.HitEntities)
        {
            if (!HasComp<MobStateComponent>(hit))
                continue;
            SendFlying(ent);
            return;
        }
    }

    /// <summary>vg13 Destroy(), when it breaks.</summary>
    private void OnDestruction(EntityUid uid, VgServingTrayComponent comp, DestructionEventArgs args)
    {
        SendFlying((uid, comp));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<VgServingTrayComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var tray, out var xform))
        {
            if (tray.CheckDrop is not { } at || _timing.CurTime <= at)
                continue;
            tray.CheckDrop = null;

            // Still being thrown: landing decides. Picked back up or put away: nothing to spill.
            if (HasComp<ThrownItemComponent>(uid) || xform.GridUid is not { } grid || xform.ParentUid != grid && xform.ParentUid != xform.MapUid)
                continue;
            if (OnTable(uid))
                continue;
            Whoops((uid, tray));
        }
    }

    private bool OnTable(EntityUid tray)
    {
        foreach (var other in _lookup.GetEntitiesIntersecting(tray, LookupFlags.Static | LookupFlags.Sundries))
        {
            if (HasComp<PlaceableSurfaceComponent>(other))
                return true;
        }
        return false;
    }

    /// <summary>vg13 whoops().</summary>
    public void Whoops(Entity<VgServingTrayComponent> ent)
    {
        if (Carried(ent).Count == 0)
            return;
        _audio.PlayPvs(HitSound, ent);
        SendFlying(ent);
    }

    /// <summary>vg13 send_items_flying(): everything lands on its tile, and most of it skids a tile off somewhere.</summary>
    public void SendFlying(Entity<VgServingTrayComponent> ent)
    {
        var items = Carried(ent);
        if (items.Count == 0)
            return;
        var coords = _transform.GetMoverCoordinates(ent);
        foreach (var item in items)
        {
            _transform.SetCoordinates(item, coords);
            if (!_random.Prob(0.75f))
                continue;
            var dir = _random.Pick(Directions);
            _throwing.TryThrow(item, dir, 4f, playSound: false, doSpin: false);
        }
    }

    private static readonly Vector2[] Directions =
    [
        new(0, 1), new(1, 1), new(1, 0), new(1, -1), new(0, -1), new(-1, -1), new(-1, 0), new(-1, 1),
    ];
}
