using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.ActionBlocker;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Medical;

/// <summary>
///     vg13 /obj/machinery/sleeper: getting people in and out, the injection panel, the wake-up cycle and the emagged
///     overdose prevention system.
/// </summary>
public sealed class VgSleeperSystem : SharedVgSleeperSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _status = default!;

    public const float MaxHealth = 100;

    /// <summary>
    ///     vg13 RefreshParts()'s chemical tiers: T1 for every sleeper, then at T 6, 9 and 12 (ids are ours, names
    ///     vg13's).
    /// </summary>
    private static readonly (int Tier, string Id, string Name)[] Options =
    {
        (0, "inaprovaline", "Inaprovaline"),
        (0, "stoxin2", "Soporific Rejuvenant"),
        (0, "kelotane", "Kelotane"),
        (0, "bicaridine", "Bicaridine"),
        (0, "dexalin", "Dexalin"),
        (6, "imidazoline", "Imidazoline"),
        (6, "inacusiate", "Inacusiate"),
        (6, "tricordrazine", "Tricordrazine"),
        (9, "alkysine", "Alkysine"),
        (9, "tramadol", "Tramadol"),
        (9, "peptobismol", "Peptobismol"),
        (12, "DoctorsDelight", "Doctor's Delight"),
        (12, "rezadone", "Rezadone"),
        (12, "peridaxon", "Peridaxon"),
    };

    /// <summary>
    ///     vg13 crit_injectables.
    /// </summary>
    private const string CritInjectable = "inaprovaline";

    private const string Sedative = "stoxin2";

    /// <summary>
    ///     vg13 wakeup(): <c>remove_reagents(list(STOXIN, STOXIN2, VALERENIC_ACID, CHLORALHYDRATE), 1000)</c>.
    /// </summary>
    private static readonly string[] SleepChemicals = { "stoxin", "stoxin2", "valerenic_acid", "ChloralHydrate" };

    private const int SedativeExcuses = 8;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgSleeperComponent, VgSleeperInjectMessage>(OnInject);

        SubscribeLocalEvent<VgSleeperComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnConveyorAct);
        SubscribeLocalEvent<VgSleeperComponent, VgSleeperInfoMessage>(OnInfo);
        SubscribeLocalEvent<VgSleeperComponent, VgSleeperWakeUpMessage>(OnWakeUpMessage);
        SubscribeLocalEvent<VgSleeperComponent, VgSleeperEjectMessage>(OnEjectMessage);
        SubscribeLocalEvent<VgSleeperComponent, VgSleeperToggleAutoEjectMessage>(OnToggleAutoEject);
        SubscribeLocalEvent<VgSleeperComponent, VgSleeperRefreshMessage>(OnRefresh);
        SubscribeLocalEvent<VgSleeperComponent, EntityTerminatingEvent>(OnTerminating);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgSleeperComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.On && now >= comp.WakeAt)
                FinishWakeUp((uid, comp));

            if (now < comp.NextProcess)
                continue;

            comp.NextProcess = now + comp.ProcessInterval;
            // vg13 process(): updateUsrDialog().
            if (_power.IsPowered(uid))
                UpdateUi((uid, comp));
        }
    }

    protected override void UpdateOccupied(Entity<VgSleeperComponent> ent)
    {
        base.UpdateOccupied(ent);

        var occupied = Occupant(ent) != null;
        if (_light.TryGetLight(ent, out var light))
            _light.SetEnabled(ent, occupied && _power.IsPowered(ent.Owner), light);
        UpdateUi(ent);
    }

    private void OnTerminating(Entity<VgSleeperComponent> ent, ref EntityTerminatingEvent args)
    {
        Containers.EmptyContainer(Slot(ent), force: true);
    }

    #region Getting in and out

    /// <summary>
    ///     vg13 MouseDropTo().
    /// </summary>
    protected override void MouseDropTo(Entity<VgSleeperComponent> ent, EntityUid target, EntityUid user)
    {
        if (!_interaction.InRangeUnobstructed(user, target) || !_interaction.InRangeUnobstructed(user, ent.Owner) ||
            !_actionBlocker.CanInteract(user, ent) || Containers.IsEntityInContainer(target) || Transform(target).Anchored)
        {
            return;
        }

        PutMob(ent, target, user);
    }

    /// <summary>
    ///     vg13 attackby() with a grab.
    /// </summary>
    protected override void InsertGrabbed(Entity<VgSleeperComponent> ent, EntityUid user, Entity<VgGrabItemComponent> grab)
    {
        var victim = grab.Comp.Victim;
        if (!Fits(victim))
            return;

        if (Occupant(ent) != null)
        {
            Chat(user, Loc.GetString("vg-sleeper-occupied-bold"));
            return;
        }

        // vg13 says this here, and put_mob() says it again.
        _vgPopup.Visible(ent, VgHtml.ToMarkup(Loc.GetString("vg-sleeper-places-name",
            ("user", Who(user)), ("target", Who(victim)), ("sleeper", Name(ent)))), null, null);
        _grab.Release(grab.Comp.Grabber);
        PutMob(ent, victim, user);
    }

    /// <summary>vg13 conveyor_act(): a living mob lying on the belt is put in.</summary>
    private void OnConveyorAct(Entity<VgSleeperComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        if (!HasComp<Content.Shared.Mobs.Components.MobStateComponent>(args.Item) || !EntityManager.System<Content.Shared.Standing.StandingStateSystem>().IsDown(args.Item))
            return;
        args.Handled = PutMob(ent, args.Item, null);
    }

    /// <summary>
    ///     vg13 put_mob().
    /// </summary>
    public bool PutMob(Entity<VgSleeperComponent> ent, EntityUid target, EntityUid? user)
    {
        if (!Fits(target))
            return false;

        if (user is { } u && !HasComp<HandsComponent>(u))
            return false;

        if (Occupant(ent) != null)
        {
            if (user != null)
                Chat(user.Value, Loc.GetString("vg-sleeper-occupied", ("sleeper", Name(ent))));
            return false;
        }

        if (user != null)
            _grab.Release(user.Value);

        if (!Containers.Insert(target, Slot(ent)))
            return false;

        Chat(target, Loc.GetString("vg-sleeper-anaesthetising"));

        string message;
        if (user == null)
            message = Loc.GetString("vg-sleeper-placed", ("target", Who(target)), ("sleeper", Name(ent)));
        else if (user == target)
            message = Loc.GetString("vg-sleeper-climbs-in", ("user", Who(target)), ("sleeper", Name(ent)));
        else
            message = Loc.GetString("vg-sleeper-places", ("user", Who(user.Value)), ("target", Who(target)), ("sleeper", Name(ent)));
        _vgPopup.Visible(ent, VgHtml.ToMarkup(message), null, null);

        ent.Comp.SedativeBlock = 1;
        ent.Comp.SedativeBlockUntil = _timing.CurTime + ent.Comp.DragDelay;
        return true;
    }

    /// <summary>
    ///     vg13 verb/move_inside(): climbing in takes drag_delay.
    /// </summary>
    protected override void MoveInside(Entity<VgSleeperComponent> ent, EntityUid user)
    {
        if (!_mobState.IsAlive(user) || _status.IsParalysed(user) || !_actionBlocker.CanInteract(user, ent))
            return;

        if (Occupant(ent) != null)
        {
            Chat(user, Loc.GetString("vg-sleeper-occupied-bold-the", ("sleeper", Name(ent))));
            return;
        }

        _vgPopup.Visible(ent, VgHtml.ToMarkup(Loc.GetString("vg-sleeper-starts-climbing", ("user", Who(user)), ("sleeper", Name(ent)))),
            null, null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.DragDelay, new VgSleeperEnterDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            NeedHand = false,
        });
    }

    protected override void FinishMoveInside(Entity<VgSleeperComponent> ent, EntityUid user)
    {
        if (Occupant(ent) != null)
        {
            Chat(user, Loc.GetString("vg-sleeper-occupied-bold"));
            return;
        }

        _grab.Release(user);
        Containers.Insert(user, Slot(ent));
    }

    /// <summary>
    ///     vg13 verb/eject().
    /// </summary>
    protected override void EjectVerb(Entity<VgSleeperComponent> ent, EntityUid user)
    {
        if (!_mobState.IsAlive(user) || _status.IsParalysed(user))
            return;

        GoOut(ent);
    }

    /// <summary>
    ///     vg13 go_out().
    /// </summary>
    public bool GoOut(Entity<VgSleeperComponent> ent)
    {
        if (Occupant(ent) == null)
            return false;

        Containers.EmptyContainer(Slot(ent), force: true);
        _audio.PlayPvs(ent.Comp.HissSound, ent);
        return true;
    }

    protected override void EmagMessage(Entity<VgSleeperComponent> ent, EntityUid user)
    {
        Chat(user, Loc.GetString("vg-sleeper-emag", ("sleeper", Name(ent))));
        UpdateUi(ent);
    }

    #endregion

    #region Wake-up cycle

    protected override void AltWakeUp(Entity<VgSleeperComponent> ent, EntityUid user)
    {
        if (!_power.IsPowered(ent.Owner) || !_actionBlocker.CanInteract(user, ent))
            return;

        if (WakeUp(ent, user))
            _vgPopup.Visible(ent, VgHtml.ToMarkup(Loc.GetString("vg-sleeper-pings", ("sleeper", Name(ent)))), null, null);
    }

    /// <summary>
    ///     vg13 wakeup(): after sleeptime, the sleep chemicals are purged and the occupant wakes.
    /// </summary>
    public bool WakeUp(Entity<VgSleeperComponent> ent, EntityUid user)
    {
        if (ent.Comp.On)
        {
            Chat(user, Loc.GetString("vg-sleeper-busy", ("sleeper", Name(ent))));
            return false;
        }

        if (Occupant(ent) is not { } occupant)
        {
            Chat(user, Loc.GetString("vg-sleeper-no-occupant", ("sleeper", Name(ent))));
            return false;
        }

        switch (Stat(occupant))
        {
            case 0:
                Chat(user, Loc.GetString("vg-sleeper-already-awake"));
                return false;
            case 2:
                Chat(user, Loc.GetString("vg-sleeper-cant-wake"));
                return false;
        }

        ent.Comp.On = true;
        ent.Comp.WakeAt = _timing.CurTime + SleepTime(ent.Comp.Tier);
        ent.Comp.WakeUser = user;
        Dirty(ent);
        UpdateUi(ent);
        return true;
    }

    private void FinishWakeUp(Entity<VgSleeperComponent> ent)
    {
        ent.Comp.On = false;
        Dirty(ent);

        if (Occupant(ent) is { } occupant)
        {
            if (TryComp<BloodstreamComponent>(occupant, out var bloodstream) &&
                _solutions.ResolveSolution(occupant, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var solution))
            {
                foreach (var id in SleepChemicals)
                {
                    _solutions.RemoveReagent(bloodstream.BloodSolution.Value, id, FixedPoint2.New(1000));
                }
            }

            _status.WakeUp(occupant);
        }

        if (ent.Comp.AutoEject)
            GoOut(ent);
        else
            UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 sleeptime: faster with better parts.
    /// </summary>
    public static TimeSpan SleepTime(int tier)
    {
        return tier switch
        {
            <= 5 => TimeSpan.FromSeconds(6),
            <= 8 => TimeSpan.FromSeconds(4),
            <= 11 => TimeSpan.FromSeconds(2),
            _ => TimeSpan.FromSeconds(0.1),
        };
    }

    #endregion

    #region Panel

    protected override void Show(Entity<VgSleeperComponent> ent, EntityUid user)
    {
        if (Occupant(ent) == user || !_power.IsPowered(ent.Owner) || !_actionBlocker.CanInteract(user, ent))
            return;

        _ui.OpenUi(ent.Owner, VgSleeperUiKey.Key, user);
        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13's available_options for this sleeper.
    /// </summary>
    public IEnumerable<(string Id, string Name)> Available(VgSleeperComponent comp)
    {
        foreach (var (tier, id, name) in Options)
        {
            if (comp.Tier >= tier)
                yield return (id, name);
        }
    }

    private string? OptionName(VgSleeperComponent comp, string id)
    {
        foreach (var (option, name) in Available(comp))
        {
            if (option == id)
                return name;
        }

        return null;
    }

    private bool WorksInCrit(VgSleeperComponent comp)
    {
        return comp.Tier >= 12 || comp.Emagged;
    }

    /// <summary>
    ///     vg13 health: 100 minus every damage and halloss.
    /// </summary>
    public float Health(EntityUid uid)
    {
        var damage = _damageable.GetAllDamage(uid).DamageDict;
        var halloss = CompOrNull<VgStatusComponent>(uid)?.Halloss ?? 0;
        return MaxHealth - damage.GetValueOrDefault("Oxygen").Float() - damage.GetValueOrDefault("Toxin").Float() -
               damage.GetValueOrDefault("Burn").Float() - damage.GetValueOrDefault("Brute").Float() -
               damage.GetValueOrDefault("Clone").Float() - halloss;
    }

    /// <summary>
    ///     vg13 stat: 0 conscious, 1 unconscious, 2 dead.
    /// </summary>
    public int Stat(EntityUid uid)
    {
        if (_mobState.IsDead(uid))
            return 2;

        return _mobState.IsCritical(uid) || _status.IsParalysed(uid) || _status.IsAsleep(uid) ? 1 : 0;
    }

    public float Amount(EntityUid uid, string reagent)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream) ||
            !_solutions.TryGetSolution(uid, bloodstream.BloodSolutionName, out _, out var solution))
        {
            return 0;
        }

        return solution.GetTotalPrototypeQuantity(reagent).Float();
    }

    public void UpdateUi(Entity<VgSleeperComponent> ent)
    {
        if (!_ui.IsUiOpen(ent.Owner, VgSleeperUiKey.Key))
            return;

        _ui.SetUiState(ent.Owner, VgSleeperUiKey.Key, State(ent));
    }

    public VgSleeperState State(Entity<VgSleeperComponent> ent)
    {
        var state = new VgSleeperState
        {
            On = ent.Comp.On,
            AutoEject = ent.Comp.AutoEject,
            Amounts = new List<int>(ent.Comp.Amounts),
        };

        if (Occupant(ent) is not { } occupant)
        {
            foreach (var (id, name) in Available(ent.Comp))
            {
                state.Chemicals.Add(new VgSleeperChemical(id, name, 0, false));
            }

            return state;
        }

        var damage = _damageable.GetAllDamage(occupant).DamageDict;
        state.HasOccupant = true;
        state.Health = Health(occupant);
        state.Stat = Stat(occupant);
        if (TryComp<VgBodyComponent>(occupant, out var body))
        {
            state.Pulse = _body.GetPulse(body, true);
            state.PulseWarning = body.Pulse is VgPulse.None or VgPulse.TooFast or VgPulse.Thready;
        }

        state.Brute = damage.GetValueOrDefault("Brute").Float();
        state.Oxygen = damage.GetValueOrDefault("Oxygen").Float();
        state.Toxin = damage.GetValueOrDefault("Toxin").Float();
        state.Burn = damage.GetValueOrDefault("Burn").Float();
        state.Paralysis = _status.UnconsciousTicks(occupant);

        var crit = !WorksInCrit(ent.Comp) && state.Health < 0;
        foreach (var (id, name) in Available(ent.Comp))
        {
            var amount = Amount(occupant, id);
            // vg13: emagged, it never shows more than 20.
            if (ent.Comp.Emagged && amount > 20)
                amount = 20;
            state.Chemicals.Add(new VgSleeperChemical(id, name, amount, state.Stat == 2 || crit && id != CritInjectable));
        }

        return state;
    }

    private void OnInject(Entity<VgSleeperComponent> ent, ref VgSleeperInjectMessage args)
    {
        var user = args.Actor;
        if (Occupant(ent) is not { } occupant || Occupant(ent) == user)
            return;

        if (OptionName(ent.Comp, args.Chemical) is not { } name)
        {
            Chat(user, Loc.GetString("vg-sleeper-odd", ("chemical", VgHtml.Escape(args.Chemical))));
            return;
        }

        if (!ent.Comp.Amounts.Contains(args.Amount))
            return;

        if (Stat(occupant) == 2)
        {
            Chat(user, Loc.GetString("vg-sleeper-dead"));
        }
        else if (args.Chemical == Sedative && ent.Comp.SedativeBlock > 0 && _timing.CurTime < ent.Comp.SedativeBlockUntil)
        {
            Chat(user, ent.Comp.SedativeBlock < 3
                ? Loc.GetString("vg-sleeper-sedative-not-ready")
                : Loc.GetString($"vg-sleeper-sedative-excuse-{_random.Next(SedativeExcuses)}"));
            ent.Comp.SedativeBlock++;
        }
        else if (!WorksInCrit(ent.Comp) && Health(occupant) < 0 && args.Chemical != CritInjectable)
        {
            Chat(user, Loc.GetString("vg-sleeper-crit"));
        }
        else
        {
            InjectChemical(ent, user, occupant, args.Chemical, name, args.Amount);
        }

        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 inject_chemical().
    /// </summary>
    public void InjectChemical(Entity<VgSleeperComponent> ent, EntityUid user, EntityUid occupant, string chemical, string name, int amount)
    {
        if (!HasComp<BloodstreamComponent>(occupant))
        {
            Chat(user, Loc.GetString("vg-sleeper-no-bloodstream"));
            return;
        }

        if (!ent.Comp.Emagged && Amount(occupant, chemical) + amount > 20)
        {
            Chat(user, Loc.GetString("vg-sleeper-overdose-prevention", ("chemical", name)));
            return;
        }

        _bloodstream.TryAddToBloodstream(occupant, new Solution(chemical, FixedPoint2.New(amount)));

        var now = Amount(occupant, chemical);
        if (ent.Comp.Emagged && now >= 20)
            now = 20;
        Chat(user, Loc.GetString("vg-sleeper-now-has", ("amount", VgHealthAnalyzerSystem.Num(now)), ("chemical", name)));
    }

    private void OnInfo(Entity<VgSleeperComponent> ent, ref VgSleeperInfoMessage args)
    {
        if (OptionName(ent.Comp, args.Chemical) is not { } name ||
            !_proto.TryIndex<ReagentPrototype>(args.Chemical, out var reagent))
        {
            return;
        }

        Chat(args.Actor, Loc.GetString("vg-sleeper-info", ("chemical", name),
            ("description", VgHtml.Escape(reagent.LocalizedDescription))));
    }

    private void OnWakeUpMessage(Entity<VgSleeperComponent> ent, ref VgSleeperWakeUpMessage args)
    {
        if (Occupant(ent) != args.Actor)
            WakeUp(ent, args.Actor);
    }

    private void OnEjectMessage(Entity<VgSleeperComponent> ent, ref VgSleeperEjectMessage args)
    {
        if (Occupant(ent) != args.Actor)
            GoOut(ent);
    }

    private void OnToggleAutoEject(Entity<VgSleeperComponent> ent, ref VgSleeperToggleAutoEjectMessage args)
    {
        ent.Comp.AutoEject = !ent.Comp.AutoEject;
        Dirty(ent);
        UpdateUi(ent);
    }

    private void OnRefresh(Entity<VgSleeperComponent> ent, ref VgSleeperRefreshMessage args)
    {
        UpdateUi(ent);
    }

    #endregion

    private void Chat(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }

    private string Who(EntityUid uid)
    {
        return VgHtml.Escape(Identity.Name(uid, EntityManager));
    }

    private new string Name(EntityUid uid)
    {
        return VgHtml.Escape(base.Name(uid));
    }
}
