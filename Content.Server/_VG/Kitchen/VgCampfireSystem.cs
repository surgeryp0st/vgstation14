using System.Linq;
using Content.Server.Administration;
using Content.Shared.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Stack;
using Content.Shared._VG.Body;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Atmos;
using Content.Shared.Clothing.Components;
using Content.Shared.Clumsy.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Stacks;
using Content.Shared.StatusEffectNew;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Temperature;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Content.Shared.Tools;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>Raised on a cooktop each pan tick: vg13 can_cook(). Cancel it to keep the pan from cooking.</summary>
[ByRefEvent]
public record struct VgCooktopCanCookEvent(bool Cancelled = false);

/// <summary>Raised on a cooktop when a pan goes on it or comes off (vg13 on_cook_start() / on_cook_stop()).</summary>
[ByRefEvent]
public readonly record struct VgCooktopVesselEvent(bool Cooking);

/// <summary>
///     vg13 spaceheater.dm campfire, stove and fireplace; the burnt campfire decal; the spit's campfire check and
///     dismantling (cooking_machines.dm); the cosmic grill (lostcrate.dm). Server-side, as atmos is.
/// </summary>
public sealed class VgCampfireSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedTemperatureSystem _temperature = default!;
    [Dependency] private Content.Server._VG.Chemistry.Machines.VgChemTemperSystem _temper = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 SS_WAIT_MACHINERY.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);

    private const float PlankFuel = 250;
    private const int MaxPlanks = 4;
    private static readonly ProtoId<StackPrototype> Wood = "WoodPlank";
    private static readonly ProtoId<DamageTypePrototype> Burn = "Heat";

    /// <summary>vg13 molar_density(GAS_OXYGEN) < 5 / CELL_VOLUME: under 5 moles of oxygen on the tile, no fire.</summary>
    private const float MinOxygen = 5;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCampfireComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgCampfireComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgCampfireComponent, InteractUsingEvent>(OnInteractUsing, after: new[] { typeof(VgPanSystem) }, before: new[] { typeof(VgCookingMachineSystem) });
        SubscribeLocalEvent<VgCampfireComponent, InteractHandEvent>(OnInteractHand, after: new[] { typeof(VgPanSystem) });
        SubscribeLocalEvent<VgCampfireComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<VgCampfireComponent, VgCampfireWarmDoAfterEvent>(OnWarm);
        SubscribeLocalEvent<VgCampfireComponent, VgCampfireScatterDoAfterEvent>(OnScatter);
        SubscribeLocalEvent<VgCampfireComponent, IsHotEvent>(OnIsHot);
        SubscribeLocalEvent<VgCampfireComponent, StepTriggerAttemptEvent>(OnStepAttempt);
        SubscribeLocalEvent<VgCampfireComponent, StepTriggeredOnEvent>(OnStepped);
        SubscribeLocalEvent<VgCampfireComponent, VgCooktopCanCookEvent>(OnCanCook);
        SubscribeLocalEvent<VgCampfireComponent, EntityTerminatingEvent>(OnTerminating);

        SubscribeLocalEvent<VgCampfireBurntComponent, InteractUsingEvent>(OnBurntInteractUsing, after: new[] { typeof(VgPanSystem) }, before: new[] { typeof(VgCookingMachineSystem) });

        SubscribeLocalEvent<VgSpitComponent, InteractUsingEvent>(OnSpitInteractUsing, after: new[] { typeof(VgPanSystem) }, before: new[] { typeof(VgCookingMachineSystem) });
        SubscribeLocalEvent<VgSpitComponent, VgSpitDismantleDoAfterEvent>(OnSpitDismantle);

        SubscribeLocalEvent<VgCosmicGrillComponent, VgCooktopCanCookEvent>(OnCosmicCanCook);
        SubscribeLocalEvent<VgCosmicGrillComponent, VgCooktopVesselEvent>(OnCosmicVessel);
    }

    private void OnMapInit(Entity<VgCampfireComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextTick = _timing.CurTime + Tick;
        UpdateIcon(ent);
    }

    // ---------------------------------------------------------------- wood

    private bool IsWood(EntityUid item) =>
        TryComp<StackComponent>(item, out var stack) && stack.StackTypeId == Wood;

    /// <summary>vg13 addWood(): how many planks would fit.</summary>
    public int MaxWood(Entity<VgCampfireComponent> ent, EntityUid wood) =>
        Math.Min(Math.Min(_stack.GetCount(wood), MaxPlanks), (int) MathF.Floor((ent.Comp.MaxFuel - ent.Comp.Fuel) / PlankFuel));

    /// <summary>vg13 addWood() after the input(): burns that many planks of the stack.</summary>
    public int AddWood(Entity<VgCampfireComponent> ent, EntityUid wood, EntityUid user, int count)
    {
        count = Math.Clamp(count, 0, MaxWood(ent, wood));
        if (count == 0 || !_stack.TryUse(wood, count))
            return 0;

        _vgPopup.Visible(ent, Loc.GetString("vg-campfire-add-wood-others", ("user", user), ("fire", ent.Owner)),
            Loc.GetString("vg-campfire-add-wood-self", ("fire", ent.Owner)), null);
        ent.Comp.Fuel = Math.Min(ent.Comp.Fuel + count * PlankFuel, ent.Comp.MaxFuel);
        UpdateIcon(ent);
        return count;
    }

    /// <summary>vg13 input(): "How much wood would you like to add?"</summary>
    private void AskWood(Entity<VgCampfireComponent> ent, EntityUid wood, EntityUid user)
    {
        var max = MaxWood(ent, wood);
        if (max == 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-campfire-no-room", ("fire", ent.Owner)), null);
            return;
        }

        if (!TryComp<ActorComponent>(user, out var actor))
        {
            AddWood(ent, wood, user, max);
            return;
        }

        _dialog.OpenDialog<int>(actor.PlayerSession,
            Loc.GetString("vg-campfire-add-wood-title", ("fire", ent.Owner)),
            Loc.GetString("vg-campfire-add-wood-prompt", ("max", max)),
            count =>
            {
                if (Deleted(ent) || Deleted(wood) || !_hands.IsHolding(user, wood) ||
                    !_interaction.InRangeUnobstructed(user, ent.Owner))
                {
                    return;
                }

                AddWood(ent, wood, user, count);
            });
    }

    [Dependency] private SharedInteractionSystem _interaction = default!;

    private int Recoverable(VgCampfireComponent comp) => (int) MathF.Floor(comp.Fuel / PlankFuel);

    private bool CanRecover(VgCampfireComponent comp) => !comp.Lit && comp.Campfire;

    /// <summary>vg13 recoverWood(): planks back out of a campfire that isn't lit, into your hands.</summary>
    public int RecoverWood(Entity<VgCampfireComponent> ent, EntityUid user, int count)
    {
        if (!CanRecover(ent.Comp))
            return 0;
        count = Math.Clamp(count, 0, Recoverable(ent.Comp));
        if (count == 0)
            return 0;

        ent.Comp.Fuel -= count * PlankFuel;
        var planks = _stack.SpawnAtPosition(count, Wood, Transform(ent).Coordinates);
        _hands.PickupOrDrop(user, planks);
        _vgPopup.Visible(ent, Loc.GetString("vg-campfire-recover-others", ("user", user), ("fire", ent.Owner)),
            Loc.GetString("vg-campfire-recover-self", ("count", count), ("fire", ent.Owner)), null);
        UpdateIcon(ent);
        return count;
    }

    private void AskRecover(Entity<VgCampfireComponent> ent, EntityUid user)
    {
        var max = Recoverable(ent.Comp);
        if (max == 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-campfire-recover-none", ("fire", ent.Owner)), null);
            return;
        }

        if (!TryComp<ActorComponent>(user, out var actor))
        {
            RecoverWood(ent, user, max);
            return;
        }

        _dialog.OpenDialog<int>(actor.PlayerSession,
            Loc.GetString("vg-campfire-recover-title", ("fire", ent.Owner)),
            Loc.GetString("vg-campfire-recover-prompt", ("max", max)),
            count =>
            {
                if (Deleted(ent) || !_interaction.InRangeUnobstructed(user, ent.Owner))
                    return;
                RecoverWood(ent, user, count);
            });
    }

    // ---------------------------------------------------------------- interaction

    private void OnExamined(Entity<VgCampfireComponent> ent, ref ExaminedEvent args)
    {
        if (CanRecover(ent.Comp))
            args.PushMarkup(Loc.GetString("vg-campfire-examine-cool"));
    }

    private void OnInteractUsing(Entity<VgCampfireComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var user = args.User;
        var item = args.Used;

        if (ent.Comp.Fireplace && HasStockingSpace(ent) && IsShoes(item))
        {
            args.Handled = true;
            var stocking = _container.EnsureContainer<Container>(ent, ent.Comp.StockingContainer);
            if (_hands.TryDropIntoContainer(user, item, stocking))
                UpdateIcon(ent);
            return;
        }

        if (IsWood(item))
        {
            args.Handled = true;
            AskWood(ent, item, user);
            return;
        }

        var hot = new IsHotEvent();
        RaiseLocalEvent(item, hot);
        if (!hot.IsHot || ent.Comp.Lit || ent.Comp.Fuel <= 0)
            return;

        args.Handled = true;
        if (!HasOxygen(ent))
        {
            _vgPopup.Self(user, Loc.GetString("vg-campfire-no-oxygen", ("fire", ent.Owner)), null);
            return;
        }

        Light(ent, LightMessage(item, user, ent));
    }

    /// <summary>vg13 attackby(): the lighting messages, "all stolen from cigarette code".</summary>
    private string LightMessage(EntityUid item, EntityUid user, EntityUid fire)
    {
        if (IsA(item, "BaseBrandedLighter"))
        {
            if (Clumsy(user) && _random.Prob(0.5f))
            {
                _flammable.AdjustFireStacks(user, 0.5f, ignite: true);
                _audio.PlayPvs(new SoundPathSpecifier("/Audio/_VG/Effects/bamf.ogg"), user, AudioParams.Default.WithVolume(-6));
                return Loc.GetString("vg-campfire-light-zippo-clumsy", ("user", user), ("fire", fire), ("item", item));
            }

            return Loc.GetString("vg-campfire-light-zippo", ("user", user), ("fire", fire), ("item", item));
        }

        if (IsA(item, "BaseLighter"))
            return Loc.GetString("vg-campfire-light-lighter", ("user", user), ("fire", fire), ("item", item));
        if (HasComp<WelderComponent>(item))
            return Loc.GetString("vg-campfire-light-welder", ("user", user), ("fire", fire), ("item", item));
        if (HasComp<ItemToggleMeleeWeaponComponent>(item))
            return Loc.GetString("vg-campfire-light-esword", ("user", user), ("fire", fire), ("item", item));
        if (IsA(item, "Igniter"))
            return Loc.GetString("vg-campfire-light-igniter", ("user", user), ("fire", fire), ("item", item));
        return Loc.GetString("vg-campfire-light", ("user", user), ("fire", fire), ("item", item));
    }

    private bool IsA(EntityUid uid, string parent)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return false;
        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (id == parent)
                return true;
        }

        return false;
    }

    private bool Clumsy(EntityUid user) => _statusEffects.HasEffectComp<ClumsyGrabStatusEffectComponent>(user);

    /// <summary>vg13 light(): the message, the fire, the embers decal gone.</summary>
    public void Light(Entity<VgCampfireComponent> ent, string? message = null)
    {
        if (ent.Comp.Lit)
            return;
        if (message != null)
            _vgPopup.Visible(ent, message, null, null);
        ent.Comp.Lit = true;
        ent.Comp.NextTick = _timing.CurTime + Tick;
        UpdateIcon(ent);
    }

    /// <summary>
    ///     vg13 interact(): lit, you warm your hands for 5 s (clumsy people put them in it); a cold campfire offers
    ///     to give its wood back or be scattered (here, the alt verbs).
    /// </summary>
    private void OnInteractHand(Entity<VgCampfireComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.Lit)
        {
            args.Handled = true;
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(5),
                new VgCampfireWarmDoAfterEvent(), ent, target: ent)
            {
                BreakOnMove = true,
                NeedHand = true,
            });
            return;
        }

        if (!CanRecover(ent.Comp))
            return;
        args.Handled = true;
        _vgPopup.Self(args.User, WoodText(ent.Comp), null);
    }

    private string WoodText(VgCampfireComponent comp)
    {
        var recoverable = Recoverable(comp);
        if (recoverable > 0)
            return Loc.GetString("vg-campfire-wood", ("count", recoverable), ("partly", comp.Fuel > recoverable * PlankFuel));
        return Loc.GetString(comp.Fuel > 0 ? "vg-campfire-wood-almost" : "vg-campfire-wood-none");
    }

    private void OnWarm(Entity<VgCampfireComponent> ent, ref VgCampfireWarmDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;
        var user = args.User;

        if (Clumsy(user) && _random.Prob(0.5f))
        {
            _vgPopup.Visible(user, Loc.GetString("vg-campfire-hands-others", ("user", user), ("fire", ent.Owner)),
                Loc.GetString("vg-campfire-hands-self", ("fire", ent.Owner)), null);
            var hand = _random.Prob(0.5f) ? VgLimbs.LeftHand : VgLimbs.RightHand;
            _damageable.TryChangeDamage(user, new DamageSpecifier(_proto.Index(Burn), 10).WithVgZone(hand), origin: ent);
        }
        else
        {
            _vgPopup.Visible(user, Loc.GetString("vg-campfire-warm-others", ("user", user), ("fire", ent.Owner)),
                Loc.GetString("vg-campfire-warm-self", ("fire", ent.Owner)), null);
        }

        WarmBody(user, 2);
    }

    private void WarmBody(EntityUid mob, float kelvin)
    {
        if (TryComp<TemperatureComponent>(mob, out var temperature))
            _temperature.VgSetTemperature((mob, temperature), temperature.Temperature + kelvin);
    }

    private void OnVerbs(Entity<VgCampfireComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !CanRecover(ent.Comp))
            return;
        var user = args.User;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-campfire-verb-recover"),
            Act = () => AskRecover(ent, user),
            Priority = 1,
        });
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-campfire-verb-scatter"),
            Act = () =>
            {
                _vgPopup.Visible(ent, Loc.GetString("vg-campfire-scatter-start-others", ("user", user), ("fire", ent.Owner)),
                    Loc.GetString("vg-campfire-scatter-start-self", ("fire", ent.Owner)), null);
                _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(3),
                    new VgCampfireScatterDoAfterEvent(), ent, target: ent)
                {
                    BreakOnMove = true,
                    NeedHand = true,
                });
            },
        });
    }

    /// <summary>vg13 "Scatter campfire": the whole planks come back on the floor and the campfire is gone.</summary>
    private void OnScatter(Entity<VgCampfireComponent> ent, ref VgCampfireScatterDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !CanRecover(ent.Comp))
            return;
        args.Handled = true;
        Scatter(ent, args.User);
    }

    public void Scatter(Entity<VgCampfireComponent> ent, EntityUid user)
    {
        var planks = Recoverable(ent.Comp);
        if (planks > 0)
            _stack.SpawnAtPosition(planks, Wood, Transform(ent).Coordinates);
        _vgPopup.Visible(ent, Loc.GetString("vg-campfire-scatter-others", ("user", user), ("fire", ent.Owner)),
            Loc.GetString("vg-campfire-scatter-self", ("fire", ent.Owner)), null);
        QueueDel(ent);
    }

    /// <summary>A lit fire lights cigarettes (and anything else that asks whether it's hot).</summary>
    private void OnIsHot(Entity<VgCampfireComponent> ent, ref IsHotEvent args)
    {
        args.IsHot |= ent.Comp.Lit;
    }

    private void OnStepAttempt(Entity<VgCampfireComponent> ent, ref StepTriggerAttemptEvent args)
    {
        args.Continue = ent.Comp.Lit && ent.Comp.IgnitesCrossers && HasComp<MobStateComponent>(args.Tripper);
    }

    /// <summary>vg13 Crossed(): one fire stack, and alight.</summary>
    private void OnStepped(Entity<VgCampfireComponent> ent, ref StepTriggeredOnEvent args)
    {
        if (!ent.Comp.Lit || !ent.Comp.IgnitesCrossers || !TryComp<FlammableComponent>(args.Tripper, out var flammable))
            return;
        var wasOnFire = flammable.OnFire;
        _flammable.AdjustFireStacks(args.Tripper, 1, flammable, ignite: true);
        if (!wasOnFire && flammable.OnFire)
        {
            _vgPopup.Visible(args.Tripper, Loc.GetString("vg-campfire-walk-in-others", ("user", args.Tripper), ("fire", ent.Owner)),
                Loc.GetString("vg-campfire-walk-in-self", ("fire", ent.Owner)), null);
        }
    }

    private void OnCanCook(Entity<VgCampfireComponent> ent, ref VgCooktopCanCookEvent args)
    {
        if (!ent.Comp.Lit)
            args.Cancelled = true;
    }

    private void OnTerminating(Entity<VgCampfireComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_container.TryGetContainer(ent, ent.Comp.StockingContainer, out var stocking))
            _container.EmptyContainer(stocking);
    }

    // ---------------------------------------------------------------- fireplace

    private bool IsShoes(EntityUid item) =>
        TryComp<ClothingComponent>(item, out var clothing) && (clothing.Slots & SlotFlags.FEET) != 0;

    private bool HasStockingSpace(Entity<VgCampfireComponent> ent) =>
        !_container.TryGetContainer(ent, ent.Comp.StockingContainer, out var stocking) || stocking.ContainedEntities.Count == 0;

    // ---------------------------------------------------------------- burnt campfire

    /// <summary>vg13 /obj/effect/decal/cleanable/campfire attackby(): wood builds a campfire on it again.</summary>
    private void OnBurntInteractUsing(Entity<VgCampfireBurntComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsWood(args.Used))
            return;
        args.Handled = true;

        var used = args.Used;
        var user = args.User;
        if (!TryComp<ActorComponent>(user, out var actor))
        {
            Rebuild(ent, used, user, MaxPlanks);
            return;
        }

        var max = Math.Min(_stack.GetCount(used), MaxPlanks);
        _dialog.OpenDialog<int>(actor.PlayerSession,
            Loc.GetString("vg-campfire-add-wood-title", ("fire", ent.Owner)),
            Loc.GetString("vg-campfire-add-wood-prompt", ("max", max)),
            count =>
            {
                if (Deleted(ent) || Deleted(used) || !_hands.IsHolding(user, used))
                    return;
                Rebuild(ent, used, user, count);
            });
    }

    public void Rebuild(Entity<VgCampfireBurntComponent> ent, EntityUid wood, EntityUid user, int count)
    {
        var campfire = Spawn(ent.Comp.Campfire, Transform(ent).Coordinates);
        var comp = Comp<VgCampfireComponent>(campfire);
        comp.Fuel = 0;
        if (AddWood((campfire, comp), wood, user, count) > 0)
            QueueDel(ent);
        else
            Del(campfire);
    }

    // ---------------------------------------------------------------- cosmic grill

    /// <summary>vg13 cosmic grill can_cook(): floating in space.</summary>
    private void OnCosmicCanCook(Entity<VgCosmicGrillComponent> ent, ref VgCooktopCanCookEvent args)
    {
        if (!InSpace(ent))
            args.Cancelled = true;
    }

    public bool InSpace(EntityUid uid)
    {
        if (_container.IsEntityInContainer(uid))
            return false;
        var xform = Transform(uid);
        if (xform.GridUid == null)
            return true;
        return _turf.GetTileRef(xform.Coordinates) is not { } tile || _turf.IsSpace(tile);
    }

    private void OnCosmicVessel(Entity<VgCosmicGrillComponent> ent, ref VgCooktopVesselEvent args)
    {
        _appearance.SetData(ent, VgCosmicGrillVisuals.Active, args.Cooking);
    }

    // ---------------------------------------------------------------- spit

    /// <summary>vg13 spit validateIngredient(): a lit campfire under it. Null if it can cook.</summary>
    public string? SpitCampfireCheck(EntityUid spit)
    {
        var found = false;
        foreach (var fire in _lookup.GetEntitiesInRange<VgCampfireComponent>(Transform(spit).Coordinates, 0.4f))
        {
            found = true;
            if (fire.Comp.Lit)
                return null;
        }

        return found ? "vg-spit-not-lit" : "vg-spit-no-campfire";
    }

    /// <summary>vg13 spit attackby(): a crowbar takes it apart in 3 s, back into a plank.</summary>
    private void OnSpitInteractUsing(Entity<VgSpitComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, Prying))
            return;
        args.Handled = true;
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(3),
            new VgSpitDismantleDoAfterEvent(), ent, target: ent, used: args.Used)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private static readonly ProtoId<ToolQualityPrototype> Prying = "Prying";

    private void OnSpitDismantle(Entity<VgSpitComponent> ent, ref VgSpitDismantleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryComp<VgCookingMachineComponent>(ent, out var machine))
            return;
        args.Handled = true;
        _vgPopup.Visible(args.User, Loc.GetString("vg-spit-dismantle-others", ("user", args.User), ("spit", ent.Owner)),
            Loc.GetString("vg-spit-dismantle-self", ("spit", ent.Owner)), null);
        if (_container.TryGetContainer(ent, machine.Container, out var slot))
            _container.EmptyContainer(slot);
        machine.Active = false;
        _stack.SpawnAtPosition(1, Wood, Transform(args.User).Coordinates);
        QueueDel(ent);
    }

    // ---------------------------------------------------------------- process

    private bool HasOxygen(EntityUid uid)
    {
        var air = _atmos.GetContainingMixture(uid, excite: false);
        return air != null && air.GetMoles(Gas.Oxygen) * Atmospherics.CellVolume / air.Volume >= MinOxygen;
    }

    /// <summary>vg13 min(Floor((charge - 1) / (maxcharge / 4)) + 1, 4).</summary>
    private static int Intensity(VgCampfireComponent comp) =>
        Math.Min((int) MathF.Floor((comp.Fuel - 1) / (comp.MaxFuel / 4)) + 1, 4);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgCampfireComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Lit || now < comp.NextTick)
                continue;
            comp.NextTick = now + Tick;
            Process((uid, comp));
        }
    }

    /// <summary>vg13 space_heater process() then campfire process().</summary>
    public void Process(Entity<VgCampfireComponent> ent)
    {
        var comp = ent.Comp;
        if (!comp.Lit)
            return;

        // space_heater/process(): heat the air like a space heater while there's wood.
        if (comp.Fuel > 0)
        {
            var env = _atmos.GetContainingMixture(ent.Owner, excite: true);
            var target = comp.SetTemperature + Atmospherics.T0C;
            if (env != null && env.TotalMoles > 0 && !MathHelper.CloseTo(env.Temperature, target))
            {
                var removed = env.RemoveVolume(comp.IntakeRate * Atmospherics.CellVolume);
                var capacity = _atmos.GetHeatCapacity(removed, true);
                if (capacity > 0)
                {
                    removed.Temperature = removed.Temperature < target
                        ? MathF.Min(removed.Temperature + comp.HeatingPower / capacity, 1000)
                        : MathF.Max(removed.Temperature - comp.HeatingPower / capacity, Atmospherics.TCMB);
                    // vg13 drain_powersource(): cell.use(heating_power / 20000).
                    comp.Fuel = MathF.Max(0, comp.Fuel - comp.HeatingPower / 20000);
                }
                _atmos.Merge(env, removed);
            }

            // vg13: carbons in view, by distance, until body temperature is reworked.
            var xform = Transform(ent);
            if (xform.GridUid != null && !InSpace(ent))
            {
                var coords = _transform.GetMapCoordinates(ent, xform);
                foreach (var mob in _lookup.GetEntitiesInRange<TemperatureComponent>(coords, comp.LightRange))
                {
                    if (!HasComp<MobStateComponent>(mob))
                        continue;
                    var distance = (int) MathF.Round((_transform.GetMapCoordinates(mob).Position - coords.Position).Length());
                    WarmBody(mob, 0.01f * comp.SetTemperature / (distance + 1));
                }
            }
        }
        else
        {
            PutOut(ent);
            return;
        }

        // campfire/process().
        var charge = (int) MathF.Floor(comp.Fuel / 10);
        if (charge != comp.LastCharge)
            UpdateIcon(ent);
        if (comp.Fuel <= 0 && comp.Campfire || !HasOxygen(ent))
        {
            PutOut(ent);
            return;
        }

        comp.LastCharge = charge;
        // vg13 playsound(src, pick(comfyfire), (charge / 250) * 5, 1, -1): up to 20% volume.
        var volume = SharedAudioSystem.GainToVolume(MathF.Max(0.01f, comp.Fuel / PlankFuel * 5 / 100));
        _audio.PlayPvs(comp.FireSound, ent, AudioParams.Default.WithVolume(volume).WithVariation(0.05f).WithMaxDistance(5));

        // vg13: a cauldron on a fire that can cook is heated like a pan on it.
        if (!TryComp<VgCooktopComponent>(ent, out var cooktop))
            return;
        var canCook = new VgCooktopCanCookEvent();
        RaiseLocalEvent(ent, ref canCook);
        if (canCook.Cancelled)
            return;
        foreach (var near in _lookup.GetEntitiesInRange<VgCauldronComponent>(Transform(ent).Coordinates, 0.4f))
        {
            _temper.Heat(near.Owner, cooktop.Energy, cooktop.Temperature);
        }
    }

    /// <summary>
    ///     vg13 putOutFire(): a campfire with wood left just goes out; one without burns out into a burnt campfire,
    ///     embers fading on it. A stove or fireplace dies down.
    /// </summary>
    public void PutOut(Entity<VgCampfireComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Campfire)
        {
            if (comp.Fuel > 0)
            {
                comp.Lit = false;
                UpdateIcon(ent);
                return;
            }

            var coords = Transform(ent).Coordinates;
            var burnt = Spawn(comp.Burnt, coords);
            if (comp.Embers is { } embers)
                Spawn(embers, coords);
            _transform.SetLocalRotation(burnt, Angle.Zero);
            QueueDel(ent);
            return;
        }

        if (comp.Lit)
            _vgPopup.Visible(ent, Loc.GetString("vg-campfire-dies-down", ("fire", ent.Owner)), null, null);
        comp.Lit = false;
        UpdateIcon(ent);
        if (comp.Embers is { } stoveEmbers && !comp.Fireplace)
            Spawn(stoveEmbers, Transform(ent).Coordinates);
    }

    /// <summary>vg13 update_icon(): the fire's intensity sets the icon, the light and the target temperature.</summary>
    public void UpdateIcon(Entity<VgCampfireComponent> ent)
    {
        var comp = ent.Comp;
        var lightRadius = 0f;
        var lightPower = 0f;
        string state;
        if (comp.Fireplace)
        {
            state = comp.BaseState;
            string fire = string.Empty;
            var glow = false;
            if (comp.Lit)
            {
                glow = comp.Fuel > 150;
                var level = comp.Fuel switch
                {
                    >= 750 => 4,
                    >= 500 => 3,
                    >= 250 => 2,
                    >= 150 => 1,
                    >= 15 => 0,
                    _ => -1,
                };
                if (level >= 0)
                    fire = $"fireplace_fire{level}";
                lightRadius = MathF.Max(1.1f, comp.Fuel / 100);
                lightPower = comp.LightPower;
                comp.SetTemperature = 15 + 5 * Intensity(comp);
            }

            _appearance.SetData(ent, VgCampfireVisuals.Fire, fire);
            _appearance.SetData(ent, VgCampfireVisuals.Glow, glow);
            var stocking = _container.TryGetContainer(ent, comp.StockingContainer, out var container) &&
                           container.ContainedEntities.Any(IsShoes);
            _appearance.SetData(ent, VgCampfireVisuals.Stocking, stocking);
        }
        else if (comp.Lit)
        {
            var intensity = Intensity(comp);
            state = comp.BaseState + intensity;
            lightRadius = comp.LightRange + MathF.Floor(intensity / 2f);
            lightPower = comp.LightPower + 0.2f * intensity;
            comp.SetTemperature = 15 + 5 * intensity;
        }
        else
        {
            state = comp.BaseState + "0";
        }

        _appearance.SetData(ent, VgCampfireVisuals.State, state);
        if (TryComp<PointLightComponent>(ent, out var light))
        {
            _light.SetEnabled(ent, comp.Lit && lightRadius > 0, light);
            _light.SetRadius(ent, lightRadius, light);
            _light.SetEnergy(ent, lightPower, light);
        }
    }
}
