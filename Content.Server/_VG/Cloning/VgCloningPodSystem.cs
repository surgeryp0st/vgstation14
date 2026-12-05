using System.Linq;
using Content.Server._VG.Genetics;
using Content.Server._VG.Medical;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Cloning;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DragDrop;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Construction;
using Content.Shared.Tools.Systems;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.PDA;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Cloning;

/// <summary>
///     vg13 /obj/machinery/cloning/clonepod: grows a clone of a cloning record, heals its genetic damage every two
///     seconds until it reaches the pod's random heal level, and lets it out. Coming out early costs limbs and organs.
/// </summary>
public sealed class VgCloningPodSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MindSystem _minds = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private VgGeneticsSystem _genetics = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgSleeperSystem _sleeper = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedTransformSystem _xforms = default!;

    private static readonly ProtoId<TagPrototype> MeatTag = "Meat";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCloningPodComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgCloningPodComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<VgCloningPodComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCloningPodComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgCloningPodComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgCloningPodComponent, CanDropTargetEvent>(OnCanDropTarget);
        SubscribeLocalEvent<VgCloningPodComponent, DragDropTargetEvent>(OnDragDropTarget);
        SubscribeLocalEvent<VgCloningPodComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<VgCloningPodComponent, ContainerRelayMovementEntityEvent>(OnRelayMovement);
        SubscribeLocalEvent<VgCloningPodComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgCloningPodComponent, EmpPulseEvent>(OnEmp);
        SubscribeLocalEvent<VgCloningPodComponent, MachineDeconstructedEvent>(OnDeconstructed);
        SubscribeLocalEvent<VgBodyComponent, SuicideGhostEvent>(OnSuicide);
    }

    private void OnStartup(Entity<VgCloningPodComponent> ent, ref ComponentStartup args)
    {
        Slot(ent);
        UpdateVisuals(ent);
    }

    private Container Slot(EntityUid uid)
    {
        return _containers.EnsureContainer<Container>(uid, VgCloningPodComponent.ContainerId);
    }

    public IReadOnlyList<EntityUid> Occupants(EntityUid uid)
    {
        return _containers.TryGetContainer(uid, VgCloningPodComponent.ContainerId, out var container)
            ? container.ContainedEntities
            : Array.Empty<EntityUid>();
    }

    private void OnTerminating(Entity<VgCloningPodComponent> ent, ref EntityTerminatingEvent args)
    {
        // vg13 Destroy(): go_out() ejects everything.
        ent.Comp.Locked = false;
        GoOut(ent);
        _containers.EmptyContainer(Slot(ent), force: true);
    }

    #region Process

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgCloningPodComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;

            comp.NextProcess = now + comp.ProcessInterval;
            Process((uid, comp));
        }
    }

    /// <summary>vg13 process().</summary>
    public void Process(Entity<VgCloningPodComponent> ent)
    {
        var comp = ent.Comp;
        var occupants = Occupants(ent).ToList();

        // vg13: autoeject if power is lost.
        if (!_power.IsPowered(ent.Owner))
        {
            if (occupants.Count > 0)
            {
                comp.Locked = false;
                GoOut(ent);
            }

            return;
        }

        string? message = null;
        var done = 0;
        var ejectWait = _timing.CurTime < comp.EjectWaitUntil;

        foreach (var occupant in occupants)
        {
            // vg13: autoeject corpses and the mindless.
            if (_mobState.IsDead(occupant) || !_minds.TryGetMind(occupant, out _, out var mind) || mind.UserId == null)
            {
                done++;
                message ??= Loc.GetString("vg-clonepod-rejected");
                continue;
            }

            _status.Paralyse(occupant, 4);

            // vg13: so clones don't die of oxyloss in a running pod.
            if (Inaprovaline(occupant) < 30)
                _bloodstream.TryAddToBloodstream(occupant, new Solution("Inaprovaline", 60));

            // vg13: also heal some oxyloss ourselves, because inaprovaline is so bad at preventing it.
            Heal(occupant, "Oxygen", 4);

            if (_sleeper.Health(occupant) < comp.HealLevel)
            {
                // Very slow; new parts are much faster.
                Heal(occupant, "Clone", comp.TimeCoeff);
                _body.AdjustBrainLoss(occupant, -comp.TimeCoeff);
                continue;
            }

            if (!ejectWait)
            {
                done++;
                message = Loc.GetString("vg-clonepod-complete");
            }
        }

        if (!ejectWait && done > 0 && done >= occupants.Count)
        {
            ConnectedMessage(ent, message);
            comp.Locked = false;
            GoOut(ent);
        }
    }

    private float Inaprovaline(EntityUid uid)
    {
        Entity<SolutionComponent>? soln = null;
        if (!TryComp<BloodstreamComponent>(uid, out var blood) ||
            !_solutions.ResolveSolution(uid, blood.BloodSolutionName, ref soln, out var solution))
        {
            return 0;
        }

        return solution.GetTotalPrototypeQuantity("Inaprovaline").Float();
    }

    private void Heal(EntityUid uid, string type, float amount)
    {
        if (!_proto.TryIndex<Content.Shared.Damage.Prototypes.DamageTypePrototype>(type, out var proto))
            return;

        _damageable.TryChangeDamage(uid, new DamageSpecifier(proto, -amount), true, interruptsDoAfters: false);
    }

    /// <summary>vg13 connected_message(): the message shows on every connected cloning console.</summary>
    private void ConnectedMessage(EntityUid pod, string? message)
    {
        if (message == null)
            return;

        var query = EntityQueryEnumerator<VgCloningConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (!console.Pods.Contains(pod))
                continue;

            console.Temp = message;
            RaiseLocalEvent(uid, new VgCloningConsoleRefreshEvent());
        }
    }

    #endregion

    #region Cloning

    /// <summary>
    ///     vg13 growclone(): a new body from the record, the record's mind put in it. Fails if the mind's body is
    ///     alive, or its player is gone or has given up on that body.
    /// </summary>
    public EntityUid? GrowClone(Entity<VgCloningPodComponent> ent, VgDnaRecord record)
    {
        var comp = ent.Comp;
        if (comp.Mess || comp.Working)
            return null;

        if (record.Mind is not { } mindId || !TryComp<MindComponent>(mindId, out var mind))
            return null;

        // vg13: the mind's body must be dead.
        if (mind.OwnedEntity is { } owned && !HasComp<GhostComponent>(owned) && !_mobState.IsDead(owned))
            return null;

        // vg13: the player must be around, as that mind.
        if (record.UserId is not { } userId || mind.UserId != userId || !_player.TryGetSessionById(userId, out _))
            return null;

        if (!_proto.TryIndex<SpeciesPrototype>(record.Species, out var species))
            return null;

        var clone = Spawn(species.Prototype, Transform(ent).Coordinates);
        if (TryComp<VgDnaComponent>(clone, out var dna))
        {
            dna.UI = new List<int>(record.UI);
            dna.SE = new List<int>(record.SE);
            dna.UniqueEnzymes = record.UniqueEnzymes;
            dna.Species = record.Species;
            dna.TimesCloned = record.TimesCloned + 1;
            dna.Ready = true;
            _genetics.SetRealName((clone, dna), record.RealName);
            Dirty(clone, dna);
            _genetics.UpdateAppearance((clone, dna));
        }

        // vg13 growclone(): if(R.clown) H.mutations.Add(M_CLUMSY).
        if (record.Clown)
            EntityManager.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().TrySetStatusEffectDuration(clone, ClumsyStatus);

        _minds.TransferTo(mindId, clone, ghostCheckOverride: true, mind: mind);
        RemComp<VgSuicidedComponent>(mindId); // vg13 H.mind.suiciding = FALSE
        AddClone(ent, clone);
        return clone;
    }

    /// <summary>vg13 addclone(): in the pod, full of genetic damage and asleep.</summary>
    private void AddClone(Entity<VgCloningPodComponent> ent, EntityUid clone)
    {
        var comp = ent.Comp;
        if (comp.HealLevel == 0)
            comp.HealLevel = comp.Upgraded ? 100 : _random.Next(10, 41);

        if (!comp.Working)
            comp.Locked = true;
        comp.Working = true;
        comp.EjectWaitUntil = _timing.CurTime + TimeSpan.FromSeconds(3);

        EnsureComp<VgInsideClonePodComponent>(clone);
        _containers.Insert(clone, Slot(ent), force: true);

        Heal(clone, "Clone", -VgCloningPodComponent.CloneBiomass);
        _body.AdjustBrainLoss(clone, comp.Upgraded ? 0 : comp.HealLevel + 50 + _random.Next(10, 31));
        _status.Paralyse(clone, 4);

        _chatLines.ToOne(clone, VgHtml.ToMarkup(Loc.GetString("vg-clonepod-consciousness")), ChatChannel.Visual);
        UpdateVisuals(ent);
    }

    /// <summary>vg13 go_out(): the gibs of a malfunction, or the clones, with what early ejection costs them.</summary>
    public bool GoOut(Entity<VgCloningPodComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Locked)
            return false;

        var coords = OutputCoords(ent);
        if (comp.Mess)
        {
            comp.Mess = false;
            comp.Working = false;
            for (var i = 0; i < 3; i++)
                Spawn("VgGibs", coords);
            Spawn("VgGibsCore", coords);
            UpdateVisuals(ent);
            return true;
        }

        var occupants = Occupants(ent).ToList();
        if (occupants.Count == 0)
            return false;

        foreach (var occupant in occupants)
        {
            _containers.Remove(occupant, Slot(ent), force: true);
            _xforms.SetCoordinates(occupant, coords);
            RemComp<VgInsideClonePodComponent>(occupant);
            EarlyEjectionDamage(ent, occupant);

            if (TryComp<VgDnaComponent>(occupant, out var dna))
                _genetics.DomutCheck((occupant, dna));

            comp.Biomass = Math.Max(0, comp.Biomass - (int) (VgCloningPodComponent.CloneBiomass / comp.ResourceEfficiency));
        }

        comp.EjectWaitUntil = TimeSpan.Zero;
        comp.HealLevel = 0;
        comp.Working = false;
        UpdateVisuals(ent);
        return true;
    }

    /// <summary>
    ///     vg13: one roll for each 10% of the clone cycle missing (one less per improved pair of manipulators); a
    ///     quarter of them hit. Four hits take an organ, other hits a limb.
    /// </summary>
    private void EarlyEjectionDamage(Entity<VgCloningPodComponent> ent, EntityUid occupant)
    {
        var completion = Completion(ent, occupant) / 10;
        var rolls = 10 - (int) Math.Round(completion) - ((int) Math.Round(ent.Comp.ResourceEfficiency) - 1);
        var hits = 0;
        for (; rolls > 0; rolls--)
        {
            if (_random.Prob(0.25f))
                hits++;
        }

        if (!TryComp<VgBodyComponent>(occupant, out var body))
            return;

        while (hits > 0)
        {
            if (hits >= 4)
            {
                var organs = body.Organs.Keys.Where(id => id != VgOrgans.Brain).ToList();
                if (organs.Count > 0)
                {
                    body.Organs.Remove(_random.Pick(organs));
                    Dirty(occupant, body);
                }

                hits -= 4;
                continue;
            }

            // vg13: a pick landing on the torso or groin, which can't be dropped, is a free pass.
            var limb = _random.Pick(body.Limbs.Values.ToList());
            if (!limb.IsTorso && limb.IsExisting)
                _body.DropLimb((occupant, body), limb, true, message: false);
            hits--;
        }
    }

    /// <summary>vg13: how far along the clone is, out of 100.</summary>
    public float Completion(Entity<VgCloningPodComponent> ent, EntityUid occupant)
    {
        return 100 * ((_sleeper.Health(occupant) + 100) / (ent.Comp.HealLevel + 100));
    }

    /// <summary>vg13 malfunction(): the clone is lost and the pod is full of it.</summary>
    public void Malfunction(Entity<VgCloningPodComponent> ent)
    {
        var occupants = Occupants(ent).ToList();
        if (occupants.Count == 0)
            return;

        ConnectedMessage(ent, Loc.GetString("vg-clonepod-critical-error"));
        ent.Comp.Mess = true;
        foreach (var occupant in occupants)
        {
            if (_minds.TryGetMind(occupant, out var mindId, out var mind))
                _minds.TransferTo(mindId, null, createGhost: true, mind: mind);
            QueueDel(occupant);
        }

        UpdateVisuals(ent);
    }

    private void UpdateVisuals(Entity<VgCloningPodComponent> ent)
    {
        var state = VgCloningPodState.Idle;
        if (ent.Comp.Mess)
            state = VgCloningPodState.Mess;
        else if (Occupants(ent).Count > 0)
            state = Emagged(ent) ? VgCloningPodState.Emagged : VgCloningPodState.Cloning;

        _appearance.SetData(ent, VgCloningPodVisuals.State, state);

        var query = EntityQueryEnumerator<VgCloningConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.Pods.Contains(ent))
                RaiseLocalEvent(uid, new VgCloningConsoleRefreshEvent());
        }
    }

    /// <summary>vg13 addclone(): pod_e while an emagged console is connected.</summary>
    private bool Emagged(EntityUid pod)
    {
        var query = EntityQueryEnumerator<VgCloningConsoleComponent>();
        while (query.MoveNext(out _, out var console))
        {
            if (console.Emagged && console.Pods.Contains(pod))
                return true;
        }

        return false;
    }

    #endregion

    #region Interaction

    /// <summary>vg13 attackby(): an ID unlocks it early; meat is biomass.</summary>
    private void OnInteractUsing(Entity<VgCloningPodComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<IdCardComponent>(args.Used) || HasComp<PdaComponent>(args.Used))
        {
            args.Handled = true;
            if (!_access.IsAllowed(args.User, ent))
            {
                Chat(args.User, Loc.GetString("vg-clonepod-access-denied"));
                return;
            }

            if (!ent.Comp.Locked || Occupants(ent).Count == 0)
                return;

            ent.Comp.Locked = false;
            Chat(args.User, Loc.GetString("vg-clonepod-unlocked"));
            return;
        }

        // vg13 multitool_menu(): "Set Output Direction".
        if (_tools.HasQuality(args.Used, "Pulsing"))
        {
            args.Handled = true;
            CycleOutput(ent, args.User);
            return;
        }

        if (!_tags.HasTag(args.Used, MeatTag))
            return;

        args.Handled = true;
        if (!_hands.TryDrop(args.User, args.Used))
            return;

        _audio.PlayPvs(ent.Comp.BiomassSound, ent);
        Chat(args.User, Loc.GetString("vg-clonepod-processes", ("pod", VgHtml.Escape(Name(ent))),
            ("item", VgHtml.Escape(Name(args.Used)))));
        ent.Comp.Biomass += VgCloningPodComponent.BiomassChunk;
        QueueDel(args.Used);
    }

    /// <summary>vg13 attack_hand(): how far along the clone is.</summary>
    private void OnInteractHand(Entity<VgCloningPodComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || Occupants(ent).Count == 0 || !_power.IsPowered(ent.Owner))
            return;

        args.Handled = true;
        Chat(args.User, Loc.GetString("vg-clonepod-completion", ("percent", LowestCompletion(ent))));
    }

    private int LowestCompletion(Entity<VgCloningPodComponent> ent)
    {
        var lowest = 100f;
        foreach (var occupant in Occupants(ent))
            lowest = Math.Min(lowest, Completion(ent, occupant));
        return (int) Math.Round(lowest);
    }

    private void OnExamined(Entity<VgCloningPodComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("vg-clonepod-examine-biomass", ("biomass", ent.Comp.Biomass)));
        if (Occupants(ent).Count > 0 && _power.IsPowered(ent.Owner))
            args.PushMarkup(Loc.GetString("vg-clonepod-completion", ("percent", LowestCompletion(ent))));
    }

    /// <summary>vg13 MouseDropTo(): drag meat onto it and it sucks in all the meat on that tile.</summary>
    private void OnCanDropTarget(Entity<VgCloningPodComponent> ent, ref CanDropTargetEvent args)
    {
        args.CanDrop = _tags.HasTag(args.Dragged, MeatTag);
        args.Handled = true;
    }

    private void OnDragDropTarget(Entity<VgCloningPodComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || !_tags.HasTag(args.Dragged, MeatTag))
            return;

        args.Handled = true;
        if (!_power.IsPowered(ent.Owner) || _containers.IsEntityInContainer(args.Dragged))
            return;

        var any = false;
        foreach (var meat in _lookup.GetEntitiesInRange(Transform(args.Dragged).Coordinates, 0.4f))
        {
            if (!_tags.HasTag(meat, MeatTag) || _containers.IsEntityInContainer(meat))
                continue;

            ent.Comp.Biomass += VgCloningPodComponent.BiomassChunk;
            QueueDel(meat);
            any = true;
        }

        if (!any)
            return;

        _audio.PlayPvs(ent.Comp.SuckSound, ent);
        _vgPopup.Visible(ent, VgHtml.ToMarkup(Loc.GetString("vg-clonepod-sucks", ("pod", VgHtml.Escape(Name(ent))))),
            null, null);
    }

    /// <summary>vg13 verb/eject().</summary>
    private void OnGetVerbs(Entity<VgCloningPodComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || Occupants(ent).Count == 0)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-clonepod-eject-verb"),
            Category = VerbCategory.Eject,
            Act = () =>
            {
                if (_mobState.IsAlive(user) && !_status.IsParalysed(user))
                    GoOut(ent);
            },
        });
    }

    /// <summary>vg13 relaymove(): a conscious clone can let itself out, if the pod's unlocked.</summary>
    private void OnRelayMovement(Entity<VgCloningPodComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (!_mobState.IsAlive(args.Entity) || _status.IsParalysed(args.Entity) || _status.IsAsleep(args.Entity))
            return;

        GoOut(ent);
    }

    /// <summary>vg13 emag_act(): an emergency ejection.</summary>
    private void OnEmagged(Entity<VgCloningPodComponent> ent, ref GotEmaggedEvent args)
    {
        if (Occupants(ent).Count == 0)
            return;

        args.Handled = true;
        args.Repeatable = true;
        Chat(args.UserUid, Loc.GetString("vg-clonepod-emergency-eject"));
        ent.Comp.Locked = false;
        GoOut(ent);
    }

    /// <summary>vg13 emp_act(): prob(100 / severity) of a malfunction.</summary>
    private void OnEmp(Entity<VgCloningPodComponent> ent, ref EmpPulseEvent args)
    {
        Malfunction(ent);
    }

    #endregion

    /// <summary>The clown's clumsiness (vg13 M_CLUMSY).</summary>
    public static readonly EntProtoId ClumsyStatus = "StatusEffectClumsyClown";

    private static readonly Direction?[] OutputDirs = { null, Direction.North, Direction.East, Direction.South, Direction.West };

    /// <summary>vg13 set_output_dir: none, then each side in turn.</summary>
    public void CycleOutput(Entity<VgCloningPodComponent> ent, EntityUid user)
    {
        var i = Array.IndexOf(OutputDirs, ent.Comp.OutputDir);
        ent.Comp.OutputDir = OutputDirs[(i + 1) % OutputDirs.Length];
        Chat(user, Loc.GetString("vg-clonepod-output-dir",
            ("dir", ent.Comp.OutputDir is { } dir ? dir.ToString().ToLowerInvariant() : "none")));
    }

    /// <summary>vg13 output_turf(): the tile on the output side, unless it's blocked; otherwise the pod's own.</summary>
    public EntityCoordinates OutputCoords(Entity<VgCloningPodComponent> ent)
    {
        var coords = Transform(ent).Coordinates;
        if (ent.Comp.OutputDir is not { } dir)
            return coords;

        var target = coords.Offset(dir.ToVec());
        if (!_turf.TryGetTileRef(target, out var tile) || _turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable))
            return coords;
        return target;
    }

    /// <summary>vg13 crowbarDestroy(): the biomass left in it comes out as syntiflesh, a piece for every 50.</summary>
    private void OnDeconstructed(Entity<VgCloningPodComponent> ent, ref MachineDeconstructedEvent args)
    {
        var coords = Transform(ent).Coordinates;
        for (var biomass = ent.Comp.Biomass; biomass > 0; biomass -= VgCloningPodComponent.BiomassChunk)
            Spawn("VgFoodMeatSyntiflesh", coords);
        ent.Comp.Biomass = 0;
    }

    /// <summary>vg13 mind.suiciding: the mind of someone who killed themself.</summary>
    private void OnSuicide(Entity<VgBodyComponent> ent, ref SuicideGhostEvent args)
    {
        if (_minds.TryGetMind(ent, out var mindId, out _))
            EnsureComp<VgSuicidedComponent>(mindId);
    }

    private void Chat(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }
}

/// <summary>A pod's state changed: the cloning consoles it's connected to redraw.</summary>
public sealed class VgCloningConsoleRefreshEvent : EntityEventArgs;
