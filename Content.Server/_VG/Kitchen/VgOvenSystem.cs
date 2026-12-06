using Content.Server._VG.Chemistry.Machines;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using System.Linq;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 /obj/machinery/oven. See <see cref="VgOvenComponent"/>.</summary>
public sealed class VgOvenSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgChemTemperSystem _temper = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);
    private static readonly SoundSpecifier Clang = new SoundPathSpecifier("/Audio/_VG/Effects/clang.ogg");
    private static readonly ProtoId<DamageTypePrototype> Brute = "Blunt";
    private static readonly ProtoId<DamageTypePrototype> Burn = "Heat";
    private const float T0C = 273.15f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgOvenComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgOvenComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgOvenComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgOvenComponent, VgOvenSlamDoAfterEvent>(OnSlam);
    }

    private void OnMapInit(Entity<VgOvenComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.Container);
        Update(ent);
    }

    private ContainerSlot Slot(Entity<VgOvenComponent> ent) =>
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.Container);

    public EntityUid? Within(Entity<VgOvenComponent> ent) => Slot(ent).ContainedEntity;

    /// <summary>vg13 attackby(): a reagent container goes in and the oven turns on; a grabbed head gets slammed.</summary>
    private void OnInteractUsing(Entity<VgOvenComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<VgGrabItemComponent>(args.Used, out var grab))
        {
            args.Handled = true;
            var victim = grab.Victim;
            _vgPopup.Visible(args.User, Loc.GetString("vg-oven-slam-start-others", ("user", args.User), ("victim", victim), ("oven", ent.Owner)),
                Loc.GetString("vg-oven-slam-start-self", ("victim", victim), ("oven", ent.Owner)), null);
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(1), new VgOvenSlamDoAfterEvent(), ent, victim, args.Used)
            {
                BreakOnMove = true,
                NeedHand = true,
            });
            return;
        }

        if (Within(ent) != null || !_solutions.EnumerateSolutions(args.Used).Any())
            return;

        // Returning true so containers don't splash: the oven handles them.
        args.Handled = true;
        if (!_container.Insert(args.Used, Slot(ent)))
            return;
        _vgPopup.Self(args.User, Loc.GetString("vg-oven-place", ("item", args.Used), ("oven", ent.Owner)), null);
        Toggle(ent, args.User);
    }

    /// <summary>vg13 do_after_many() then the slam: 10 brute to the head, and burns while it's on.</summary>
    private void OnSlam(Entity<VgOvenComponent> ent, ref VgOvenSlamDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } victim)
            return;
        args.Handled = true;

        _audio.PlayPvs(Clang, ent);
        _vgPopup.Visible(args.User, Loc.GetString("vg-oven-slam", ("user", args.User), ("victim", victim), ("oven", ent.Owner)), null, null);
        _damageable.TryChangeDamage(victim, new DamageSpecifier(_proto.Index(Brute), 10).WithVgZone(VgLimbs.Head), origin: args.User);
        if (ent.Comp.On)
        {
            var burn = (ent.Comp.SourceTemperature - T0C) / 10f;
            _damageable.TryChangeDamage(victim, new DamageSpecifier(_proto.Index(Burn), burn).WithVgZone(VgLimbs.Head), origin: args.User);
        }
    }

    /// <summary>vg13 attack_hand(): off, the container comes out; on, it turns off.</summary>
    private void OnInteractHand(Entity<VgOvenComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.On)
        {
            args.Handled = true;
            Toggle(ent, args.User);
            return;
        }

        if (Within(ent) is not { } within)
            return;

        args.Handled = true;
        _container.Remove(within, Slot(ent), destination: Transform(args.User).Coordinates);
        _hands.PickupOrDrop(args.User, within);
        _vgPopup.Self(args.User, Loc.GetString("vg-oven-take", ("item", within), ("oven", ent.Owner)), null);
    }

    /// <summary>vg13 toggle().</summary>
    public void Toggle(Entity<VgOvenComponent> ent, EntityUid? user)
    {
        ent.Comp.On = !ent.Comp.On;
        if (ent.Comp.On)
            ent.Comp.NextTick = _timing.CurTime + Tick;
        Update(ent);
        if (user == null)
            return;

        _vgPopup.Self(user.Value, _power.IsPowered(ent)
            ? Loc.GetString(ent.Comp.On ? "vg-oven-on" : "vg-oven-off", ("oven", ent.Owner))
            : Loc.GetString("vg-oven-unplugged", ("oven", ent.Owner)), null);
    }

    private void Update(Entity<VgOvenComponent> ent)
    {
        _appearance.SetData(ent, VgOvenVisuals.On, ent.Comp.On);
        _power.SetLoad(ent.Owner, ent.Comp.On ? ent.Comp.ActiveLoad : ent.Comp.IdleLoad);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgOvenComponent>();
        while (query.MoveNext(out var uid, out var oven))
        {
            if (!oven.On || now < oven.NextTick)
                continue;
            oven.NextTick = now + Tick;

            var ent = (uid, oven);
            // vg13 process(): an unwrenched oven turns off.
            if (!Transform(uid).Anchored)
            {
                Toggle(ent, null);
                continue;
            }

            if (_power.IsPowered(uid) && Within(ent) is { } within)
                _temper.Heat(within, oven.HeatPerTick, oven.Limit);
        }
    }
}
