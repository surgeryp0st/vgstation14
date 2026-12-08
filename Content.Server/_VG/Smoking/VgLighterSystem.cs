using Content.Server.Atmos.EntitySystems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Smoking;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Temperature;
using Content.Shared.Tools.Components;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Smoking;

/// <summary>
///     vg13 lighters, matches and matchboxes (cigs_lighters.dm, storage/fancy.dm): our own rather than SS14's toggles.
///     Lit ones are hot (<see cref="IsHotEvent"/>), touch off fires on their tile each 2 s tick (vg13
///     try_hotspot_expose(TEMPERATURE_FLAME, SMALL_FLAME)) and go out where there's under 5 mol of oxygen.
/// </summary>
public sealed partial class VgLighterSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 TEMPERATURE_FLAME.</summary>
    public const float FlameTemperature = 700;

    /// <summary>vg13 SMALL_FLAME: "a match, a candle, or a lighter".</summary>
    private const float SmallFlame = 25;

    /// <summary>vg13: molar_density(GAS_OXYGEN) under 5 / CELL_VOLUME, which is 5 mol on a tile.</summary>
    private const float MinOxygen = 5f;

    /// <summary>vg13 processing_objects rate.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);

    /// <summary>vg13 fueltime: a lit lighter burns a unit of fuel every 10 s.</summary>
    private static readonly TimeSpan FuelTime = TimeSpan.FromSeconds(10);

    private TimeSpan _accumulated;

    /// <summary>
    ///     Every InteractUsingEvent subscription here: before storage (which would put a match in its box), SS14's
    ///     smoking (which would light a cigarette silently) and surgery (which would take a lit lighter on a mouth for a
    ///     cautery). The engine wants one ordering for all of them.
    /// </summary>
    private static readonly Type[] InteractUsingBefore =
        { typeof(SharedStorageSystem), typeof(SmokingSystem), typeof(Content.Shared._VG.Surgery.VgSurgerySystem) };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgLighterComponent, MapInitEvent>(OnLighterMapInit);
        SubscribeLocalEvent<VgLighterComponent, UseInHandEvent>(OnLighterUseInHand);
        SubscribeLocalEvent<VgLighterComponent, IsHotEvent>((_, comp, args) => args.IsHot |= comp.Lit);
        SubscribeLocalEvent<VgLighterComponent, ExaminedEvent>(OnLighterExamined);
        SubscribeLocalEvent<VgLighterComponent, AfterInteractEvent>(OnLighterAfterInteract);

        SubscribeLocalEvent<VgMatchComponent, MapInitEvent>(OnMatchMapInit);
        SubscribeLocalEvent<VgMatchComponent, IsHotEvent>((_, comp, args) => args.IsHot |= comp.State == VgFlameState.Lit);
        SubscribeLocalEvent<VgMatchComponent, ExaminedEvent>(OnMatchExamined);
        SubscribeLocalEvent<VgMatchComponent, InteractUsingEvent>(OnMatchInteractUsing, before: InteractUsingBefore);
        SubscribeLocalEvent<VgMatchComponent, AfterInteractEvent>(OnMatchAfterInteract);

        SubscribeLocalEvent<VgMatchboxComponent, InteractUsingEvent>(OnMatchboxInteractUsing, before: InteractUsingBefore);
        SubscribeLocalEvent<VgMatchboxComponent, EntInsertedIntoContainerMessage>(OnMatchboxInserted);
        SubscribeLocalEvent<VgMatchboxComponent, EntRemovedFromContainerMessage>((uid, comp, args) => UpdateMatchbox((uid, comp), args.Container));

        InitializeSmokables();
        InitializeCigarettes();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulated += TimeSpan.FromSeconds(frameTime);
        if (_accumulated < Tick)
            return;
        _accumulated -= Tick;

        var lighters = EntityQueryEnumerator<VgLighterComponent>();
        while (lighters.MoveNext(out var uid, out var lighter))
        {
            if (lighter.Lit)
                ProcessLighter((uid, lighter));
        }

        var matches = EntityQueryEnumerator<VgMatchComponent>();
        while (matches.MoveNext(out var uid, out var match))
        {
            if (match.State == VgFlameState.Lit)
                ProcessMatch((uid, match));
        }
    }

    // ---------------------------------------------------------------- shared bits

    /// <summary>vg13 env.molar_density(GAS_OXYGEN) >= 5 / CELL_VOLUME on the thing's tile.</summary>
    public bool HasOxygen(EntityUid uid)
    {
        return _atmos.GetContainingMixture(uid) is { } air && air.GetMoles(Gas.Oxygen) >= MinOxygen;
    }

    /// <summary>vg13 try_hotspot_expose(source_temperature, SMALL_FLAME).</summary>
    public void Expose(EntityUid uid)
    {
        var xform = Transform(uid);
        if (_transform.GetGrid((uid, xform)) is not { } grid)
            return;
        var tile = _transform.GetGridOrMapTilePosition(uid, xform);
        _atmos.HotspotExpose(grid, tile, FlameTemperature, SmallFlame, uid, soh: true);
    }

    private void SetFlame(EntityUid uid, VgFlameState state, string? baseName, string? heldPrefix)
    {
        _appearance.SetData(uid, VgFlameVisuals.State, state);
        _item.SetHeldPrefix(uid, heldPrefix);
        _light.SetEnabled(uid, state == VgFlameState.Lit);
        if (baseName == null)
            return;
        var name = state switch
        {
            VgFlameState.Lit => Loc.GetString("vg-flame-lit-name", ("name", baseName)),
            VgFlameState.Burnt => Loc.GetString("vg-flame-burnt-name", ("name", baseName)),
            _ => baseName,
        };
        _meta.SetEntityName(uid, name);
    }

    /// <summary>The thing a lit flame is in: whoever holds it (or wears it), or null.</summary>
    private EntityUid? Holder(EntityUid uid)
    {
        return _container.TryGetContainingContainer(uid, out var container) ? container.Owner : null;
    }

    // ---------------------------------------------------------------- lighters

    private void OnLighterMapInit(Entity<VgLighterComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.BaseName = Name(ent);
        if (ent.Comp.Variants.Count > 0)
            ent.Comp.Variant = _random.Pick(ent.Comp.Variants);
        SetLit(ent, ent.Comp.Lit);
    }

    public void SetLit(Entity<VgLighterComponent> ent, bool lit)
    {
        ent.Comp.Lit = lit;
        ent.Comp.NextFuel = _timing.CurTime + FuelTime;
        SetFlame(ent, lit ? VgFlameState.Lit : VgFlameState.Unlit, ent.Comp.BaseName,
            lit ? ent.Comp.Variant + "-on" : ent.Comp.Variant);
        Dirty(ent);
    }

    private void OnLighterExamined(Entity<VgLighterComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Lit ? "vg-lighter-examine-lit" : "vg-lighter-examine-unlit"));
    }

    /// <summary>vg13 attack_self(), the cheap lighter's and the Zippo's.</summary>
    private void OnLighterUseInHand(Entity<VgLighterComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        var user = args.User;
        var comp = ent.Comp;
        var item = ("item", ent.Owner);
        var who = ("user", user);

        // "Hold on there cowboy": the UseDelay. vg13 let a shoal lighter with no fuel light anyway; here it needs fuel.
        if (comp.Fuel <= 0 || (comp.RequiresOxygen || comp.Zippo) && !HasOxygen(ent))
        {
            _vgPopup.Visible(user, Loc.GetString("vg-lighter-no-flame-others", who, item),
                Loc.GetString("vg-lighter-no-flame-self", item), null);
            return;
        }

        if (comp.Zippo)
        {
            if (!comp.Lit)
            {
                _audio.PlayPvs(comp.OpenSound, ent);
                _vgPopup.Visible(user, Loc.GetString("vg-zippo-light-others", who, item),
                    Loc.GetString("vg-zippo-light-self", item), null);
                comp.Fuel--;
                SetLit(ent, true);
            }
            else
            {
                _audio.PlayPvs(comp.CloseSound, ent);
                _vgPopup.Visible(user, Loc.GetString("vg-zippo-off-others", who, item),
                    Loc.GetString("vg-zippo-off-self", item), null);
                SetLit(ent, false);
            }
            return;
        }

        if (comp.Lit)
        {
            _vgPopup.Visible(user, Loc.GetString("vg-lighter-off-others", who, item),
                Loc.GetString("vg-lighter-off-self", item), null);
            SetLit(ent, false);
            return;
        }

        _audio.PlayPvs(comp.LightSound, ent);
        // vg13: sure to light with 5 or fewer units used, then fuel/initial(fuel) of the time.
        if (comp.Fuel >= comp.MaxFuel - 5 || _random.Prob((float) comp.Fuel / comp.MaxFuel))
        {
            _vgPopup.Visible(user, Loc.GetString("vg-lighter-light-others", who, item),
                Loc.GetString("vg-lighter-light-self", item), null);
            comp.Fuel--;
            SetLit(ent, true);
        }
        else
        {
            _vgPopup.Visible(user, Loc.GetString("vg-lighter-try-others", who, item),
                Loc.GetString("vg-lighter-try-self", item), null);
        }
    }

    /// <summary>vg13 process(): fire on its tile, fuel every 10 s, and no flame without oxygen.</summary>
    private void ProcessLighter(Entity<VgLighterComponent> ent)
    {
        var comp = ent.Comp;
        Expose(ent);

        if (_timing.CurTime > comp.NextFuel)
        {
            comp.NextFuel = _timing.CurTime + FuelTime;
            if (--comp.Fuel <= 0)
            {
                comp.Fuel = 0;
                SetLit(ent, false);
                _vgPopup.Visible(ent, Loc.GetString("vg-lighter-shuts-off", ("item", ent.Owner)), null, null);
                return;
            }
        }

        if (comp.RequiresOxygen && !HasOxygen(ent))
        {
            SetLit(ent, false);
            _vgPopup.Visible(ent, Loc.GetString("vg-lighter-goes-out-weakly", ("item", ent.Owner)), null, null);
        }
    }

    /// <summary>vg13 afterattack(): a fuel tank refuels it (a lit one never gets here: it blows the tank up first).</summary>
    private void OnLighterAfterInteract(Entity<VgLighterComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (!TryComp<ReagentTankComponent>(target, out var tank) || tank.TankType != ReagentTankType.Fuel
            || !_solutions.TryGetSolution(target, "tank", out var soln, out _))
            return;

        args.Handled = true;
        var wanted = ent.Comp.MaxFuel - ent.Comp.Fuel;
        if (wanted <= 0)
            return;
        var removed = _solutions.RemoveReagent(soln.Value, new ReagentId("WeldingFuel", null), FixedPoint2.New(wanted));
        ent.Comp.Fuel += removed.Int();
        _vgPopup.Visible(args.User, Loc.GetString("vg-lighter-refuel-others", ("user", args.User), ("item", ent.Owner)),
            Loc.GetString("vg-lighter-refuel-self", ("item", ent.Owner)), null);
        _audio.PlayPvs("/Audio/_VG/Effects/refill.ogg", ent);
    }

    // ---------------------------------------------------------------- matches

    private void OnMatchMapInit(Entity<VgMatchComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.BaseName = Name(ent);
        SetMatch(ent, ent.Comp.State);
    }

    public void SetMatch(Entity<VgMatchComponent> ent, VgFlameState state)
    {
        ent.Comp.State = state;
        SetFlame(ent, state, ent.Comp.BaseName, state.ToString().ToLowerInvariant());
        Dirty(ent);
    }

    /// <summary>vg13 /match/light().</summary>
    public bool LightMatch(Entity<VgMatchComponent> ent)
    {
        if (ent.Comp.State != VgFlameState.Unlit)
            return false;
        SetMatch(ent, VgFlameState.Lit);
        return true;
    }

    private void OnMatchExamined(Entity<VgMatchComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.State switch
        {
            VgFlameState.Lit => "vg-match-examine-lit",
            VgFlameState.Burnt => "vg-match-examine-burnt",
            _ => "vg-match-examine-unlit",
        }));
    }

    /// <summary>vg13 /match/process(): 10 ticks, then burnt; out at once without oxygen.</summary>
    private void ProcessMatch(Entity<VgMatchComponent> ent)
    {
        if (--ent.Comp.Time <= 0)
        {
            SetMatch(ent, VgFlameState.Burnt);
            return;
        }

        if (!HasOxygen(ent))
        {
            SetMatch(ent, VgFlameState.Burnt);
            if (Holder(ent) is { } holder && HasComp<MobStateComponent>(holder))
                _vgPopup.Self(holder, Loc.GetString("vg-match-goes-out-weakly", ("item", ent.Owner)), null);
            return;
        }

        Expose(ent);
    }

    /// <summary>vg13 /match/attackby(): anything hot lights it.</summary>
    private void OnMatchInteractUsing(Entity<VgMatchComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.State != VgFlameState.Unlit || !IsHot(args.Used))
            return;

        args.Handled = true;
        LightMatch(ent);
        _vgPopup.Visible(args.User,
            Loc.GetString("vg-match-lit-with-others", ("user", args.User), ("item", ent.Owner), ("tool", args.Used)),
            Loc.GetString("vg-match-lit-with-self", ("item", ent.Owner), ("tool", args.Used)), null);
    }

    /// <summary>
    ///     vg13 /strike_anywhere/afterattack(): a strike-anywhere match lights on any object or floor.
    /// </summary>
    private void OnMatchAfterInteract(Entity<VgMatchComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (!ent.Comp.StrikeAnywhere || ent.Comp.State != VgFlameState.Unlit
            || args.Target is { } mob && HasComp<MobStateComponent>(mob))
            return;

        args.Handled = true;
        LightMatch(ent);
        var surface = args.Target is { } on ? Name(on) : Loc.GetString("vg-match-the-floor");
        _vgPopup.Visible(args.User,
            Loc.GetString("vg-match-strike-others", ("user", args.User), ("item", ent.Owner), ("surface", surface)),
            Loc.GetString("vg-match-strike-self", ("item", ent.Owner), ("surface", surface)), null);
        _audio.PlayPvs(ent.Comp.StrikeSound, ent);
    }

    /// <summary>vg13 /matchbox/attackby(): an unlit match struck on the box lights.</summary>
    private void OnMatchboxInteractUsing(Entity<VgMatchboxComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<VgMatchComponent>(args.Used, out var match) || match.State != VgFlameState.Unlit)
            return;

        args.Handled = true;
        LightMatch((args.Used, match));
        _audio.PlayPvs(ent.Comp.StrikeSound, ent);
    }

    /// <summary>vg13 /matchbox/handle_item_insertion() and ignite(): something hot put in lights every match.</summary>
    private void OnMatchboxInserted(Entity<VgMatchboxComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        UpdateMatchbox(ent, args.Container);
        if (!IsHot(args.Entity))
            return;

        foreach (var contained in args.Container.ContainedEntities)
        {
            if (TryComp<VgMatchComponent>(contained, out var match))
                LightMatch((contained, match));
        }
    }

    /// <summary>vg13 /matchbox/update_icon(): under a third looks empty, under 65% almost empty, then almost full.</summary>
    private void UpdateMatchbox(Entity<VgMatchboxComponent> ent, BaseContainer container)
    {
        var percent = container.ContainedEntities.Count * 100f / ent.Comp.Slots;
        var fill = percent < 33 ? VgMatchboxFill.Empty
            : percent < 65 ? VgMatchboxFill.AlmostEmpty
            : percent < 100 ? VgMatchboxFill.AlmostFull
            : VgMatchboxFill.Full;
        _appearance.SetData(ent, VgMatchboxVisuals.Fill, fill);
    }

    private bool IsHot(EntityUid uid)
    {
        var hot = new IsHotEvent();
        RaiseLocalEvent(uid, hot);
        return hot.IsHot;
    }
}
