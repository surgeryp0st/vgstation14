using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Random;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared.Clumsy;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Temperature;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Surgery;

/// <summary>
///     vg13 surgery (do_surgery() and can_operate()). Using an item on a patient lying on an operating table (or, less
///     reliably, a roller bed or table) tries every surgery step that tool can do, most important first, and starts the
///     first one that applies to the aimed limb. Predicted: the surgeon's client runs the step and its rolls.
/// </summary>
public sealed partial class VgSurgerySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private Robust.Shared.Network.INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private Content.Shared.Hands.EntitySystems.SharedHandsSystem _hands = default!;

    private const int SaltStart = 0x5017;
    private const int SaltEnd = 0x5018;

    private static readonly SoundSpecifier DiggingSound = new SoundPathSpecifier("/Audio/_VG/Items/hemostatdig.ogg");
    private static readonly SoundSpecifier GibSound = new SoundCollectionSpecifier("gib");

    private static readonly EntProtoId OperatingTable = "OperatingTable";
    // vg13 roller beds (SS14's RollerBed is an alias that inherits it).
    private static readonly EntProtoId RollerBed = "VgRollerBed";

    /// <summary>vg13 /obj/structure/bed/roller/surgery: a roller bed that's as good as an operating table.</summary>
    private static readonly EntProtoId MobileOperatingTable = "VgMobileOperatingTable";
    private static readonly EntProtoId Table = "TableBase";

    /// <summary>
    ///     Steps, most important first (vg13 sort_surgeries()).
    /// </summary>
    private readonly List<(string Id, VgSurgeryStep Step)> _steps = new();

    /// <summary>
    ///     Every entity prototype some step lists as a tool.
    /// </summary>
    private readonly HashSet<EntProtoId> _toolIds = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgBodyComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgBodyComponent, VgSurgeryDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<VgBodyComponent, VgSurgeryOrganMessage>(OnOrganChosen);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        LoadSteps();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<VgSurgeryStepPrototype>())
            LoadSteps();
    }

    private void LoadSteps()
    {
        _steps.Clear();
        _toolIds.Clear();
        foreach (var proto in _proto.EnumeratePrototypes<VgSurgeryStepPrototype>())
        {
            _steps.Add((proto.ID, proto.Step));
            _toolIds.UnionWith(proto.Step.Tools.Keys);
        }

        _steps.Sort((a, b) => b.Step.Priority != a.Step.Priority
            ? b.Step.Priority.CompareTo(a.Step.Priority)
            : string.CompareOrdinal(a.Id, b.Id));
    }

    private void OnInteractUsing(Entity<VgBodyComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // vg13: the Hippocratic Oath only holds off harm intent.
        var intent = _combat.GetIntent(args.User);
        if (intent == VgIntent.Harm)
            return;

        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(ent).Id, GetNetEntity(args.Used).Id, SaltStart);
        var operate = CanOperate(ent, args.User, random);
        if (operate == Operate.No)
            return;

        var zone = _combat.GetZone(args.User);
        if (TryStart(ent, args.User, args.Used, zone, random, doomed: operate == Operate.Doomed))
        {
            args.Handled = true;
            return;
        }

        // A wobbly table that found nothing to do is no operating table at all.
        if (operate == Operate.Doomed)
            return;

        // vg13 items with their own attack() (medical stacks, syringes...) never get this far, so only surgical tools
        // are turned away; anything else, medical stacks included, goes on to its own interaction.
        if (intent == VgIntent.Help && ToolId(args.Used) != null && !HasComp<Content.Shared._VG.Medical.VgMedicalComponent>(args.Used))
        {
            _popup.Self(args.User, Loc.GetString("vg-surgery-no-use",
                ("tool", args.Used), ("target", Identity.Entity(ent, EntityManager))), args.User, PopupType.Small);
            args.Handled = true;
        }
    }

    private enum Operate : byte
    {
        No,
        Yes,

        /// <summary>
        ///     Lying on a table or roller bed, and it didn't hold steady: the step is tried, and fails.
        /// </summary>
        Doomed,
    }

    /// <summary>
    ///     vg13 can_operate(): the patient lies on an operating table, or on a roller bed (75%) or table (66%).
    /// </summary>
    private Operate CanOperate(EntityUid target, EntityUid user, System.Random random)
    {
        if (user == target || !_standing.IsDown(target))
            return Operate.No;

        var tooBad = false;
        foreach (var other in _lookup.GetEntitiesInRange(Transform(target).Coordinates, 0.3f, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            if (Is(other, OperatingTable) || Is(other, MobileOperatingTable))
                return Operate.Yes;

            if (Is(other, RollerBed))
            {
                tooBad = true;
                if (random.Prob(75))
                    return Operate.Yes;
            }
            else if (Is(other, Table))
            {
                tooBad = true;
                if (random.Prob(66))
                    return Operate.Yes;
            }
        }

        return tooBad ? Operate.Doomed : Operate.No;
    }

    private bool Is(EntityUid uid, EntProtoId proto)
    {
        if (MetaData(uid).EntityPrototype is not { } entProto)
            return false;

        return _proto.EnumerateAllParents<EntityPrototype>(entProto.ID, includeSelf: true).Any(p => p.id == proto.Id);
    }

    /// <summary>
    ///     Which tool-table entry an item counts as: its own prototype or its nearest parent that some step lists.
    /// </summary>
    private EntProtoId? ToolId(EntityUid tool)
    {
        // vg13 laser scalpel: a cautery in cautery mode, a laser scalpel otherwise.
        if (TryComp<VgLaserScalpelComponent>(tool, out var laser))
            return laser.CauteryMode ? VgLaserScalpelComponent.CauterizeAs : VgLaserScalpelComponent.CutAs;

        if (MetaData(tool).EntityPrototype is not { } proto)
            return null;

        // Abstract parents too: tools are often listed by their base (VgBaseOrgan, ShardBase).
        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (_toolIds.Contains(id))
                return id;
        }

        return null;
    }

    /// <summary>
    ///     vg13 tool_quality(): how likely this tool is to get the step right, in percent.
    /// </summary>
    public float ToolQuality(VgSurgeryStep step, VgSurgeryArgs args)
    {
        float quality = 0;
        if (ToolId(args.Tool) is { } id && step.Tools.TryGetValue(id, out var listed))
        {
            quality = listed;
        }
        else if (step.AnyItem && HasComp<Content.Shared.Item.ItemComponent>(args.Tool))
        {
            quality = 100;
        }
        else if (step.Qualities.Count > 0 && TryComp<Content.Shared.Tools.Components.ToolComponent>(args.Tool, out var tool))
        {
            var qualities = tool.Qualities;
            foreach (var (toolQuality, value) in step.Qualities)
            {
                if (qualities.Contains(toolQuality))
                {
                    quality = value;
                    break;
                }
            }
        }

        return quality > 0 && step.ToolWorks(args) ? quality : 0;
    }

    private VgSurgeryArgs MakeArgs(Entity<VgBodyComponent> target, EntityUid user, EntityUid tool, string zone, System.Random random)
    {
        _body.TryGetLimbForZone((target, target.Comp), zone, out var limb);
        return new VgSurgeryArgs
        {
            EntityManager = EntityManager,
            Surgery = this,
            User = user,
            Target = target,
            Tool = tool,
            Zone = zone,
            Limb = limb,
            Random = random,
        };
    }

    private bool TryStart(Entity<VgBodyComponent> target, EntityUid user, EntityUid tool, string zone, System.Random random, bool doomed)
    {
        var args = MakeArgs(target, user, tool, zone, random);
        foreach (var (id, step) in _steps)
        {
            if (ToolQuality(step, args) <= 0)
                continue;

            // vg13 asks which organ before anything else; here the surgeon picks from a menu, and the step starts
            // when they do.
            if (step.ChoosesOrgan)
            {
                if (step.CanUse(args) == VgSurgeryUse.No || !step.OrganChoices(args).Any())
                    continue;

                AskOrgan(target, user, tool, id, zone, doomed);
                return true;
            }

            if (StartStep(id, step, args, doomed))
                return true;
        }

        return false;
    }

    private void AskOrgan(Entity<VgBodyComponent> target, EntityUid user, EntityUid tool, string step, string zone, bool doomed)
    {
        var choice = EnsureComp<VgSurgeryChoiceComponent>(user);
        choice.Patient = target;
        choice.Tool = tool;
        choice.Step = step;
        choice.Zone = zone;
        choice.Doomed = doomed;
        Dirty(user, choice);
        // The surgeon's client opens it at once; the server opens it for clients that didn't predict this.
        _ui.OpenUi(target.Owner, VgSurgeryUiKey.Organ, user, predicted: _net.IsClient);
    }

    /// <summary>
    ///     The organs the surgeon is choosing between, for their menu.
    /// </summary>
    public List<VgOrgan> PendingOrganChoices(EntityUid user)
    {
        if (!TryComp<VgSurgeryChoiceComponent>(user, out var choice) ||
            !TryComp<VgBodyComponent>(choice.Patient, out var body) ||
            !_proto.TryIndex<VgSurgeryStepPrototype>(choice.Step, out var proto))
        {
            return new List<VgOrgan>();
        }

        var args = MakeArgs((choice.Patient, body), user, choice.Tool, choice.Zone, new System.Random(0));
        return proto.Step.OrganChoices(args).ToList();
    }

    private void OnOrganChosen(Entity<VgBodyComponent> ent, ref VgSurgeryOrganMessage msg)
    {
        ChooseOrgan(ent, msg.Actor, msg.Organ);
    }

    /// <summary>
    ///     The surgeon picked <paramref name="organ"/> for their pending step: start it.
    /// </summary>
    public void ChooseOrgan(Entity<VgBodyComponent> ent, EntityUid user, string organ)
    {
        _ui.CloseUi(ent.Owner, VgSurgeryUiKey.Organ, user);
        if (!TryComp<VgSurgeryChoiceComponent>(user, out var choice) || choice.Patient != ent.Owner)
            return;

        RemComp<VgSurgeryChoiceComponent>(user);

        // Still holding the tool and aiming at the same place.
        if (_hands.GetActiveItem(user) != choice.Tool || _combat.GetZone(user) != choice.Zone ||
            !_proto.TryIndex<VgSurgeryStepPrototype>(choice.Step, out var proto))
        {
            return;
        }

        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(ent).Id, GetNetEntity(choice.Tool).Id, SaltStart);
        var args = MakeArgs(ent, user, choice.Tool, choice.Zone, random);
        args.Organ = organ;
        if (ToolQuality(proto.Step, args) <= 0 || proto.Step.OrganChoices(args).All(o => o.Id != organ))
            return;

        StartStep(choice.Step, proto.Step, args, choice.Doomed);
    }

    private bool StartStep(string id, VgSurgeryStep step, VgSurgeryArgs args, bool doomed)
    {
        var target = args.Target;
        var user = args.User;
        var tool = args.Tool;
        var zone = args.Zone;
        {
            var use = step.CanUse(args);
            if (use == VgSurgeryUse.No)
                return false;

            var speed = CompOrNull<VgSurgeryToolComponent>(tool)?.Speed ?? 1;
            var doAfter = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(step.Duration * speed),
                new VgSurgeryDoAfterEvent(id, zone, doomed, use == VgSurgeryUse.Squirming, args.Organ), target, target, tool)
            {
                BreakOnMove = true,
                BreakOnHandChange = true,
                NeedHand = true,
                // vg13 doing_surgery: one go at a step on a patient at a time.
                BlockDuplicate = true,
                DuplicateCondition = DuplicateConditions.SameEvent,
            };

            if (!_doAfter.TryStartDoAfter(doAfter))
                return true;

            step.Begin(args);
            BeginStep(step, args);
            return true;
        }
    }

    /// <summary>
    ///     The generic part of vg13 begin_step(): blood and the tool's sound.
    /// </summary>
    private void BeginStep(VgSurgeryStep step, VgSurgeryArgs args)
    {
        // vg13: robotic limbs and pegs don't bleed on the surgeon.
        if (step.BloodLevel > 0 && args.Limb is { IsOrganic: true } && !args.Limb.IsPeg && _net.IsServer)
            _body.SurgeryBlood(args.Target, args.User, args.Tool, step.BloodLevel > 1);

        if (step.BloodLevel > 1 && args.Limb is { IsOrganic: true })
            _audio.PlayPredicted(GibSound, args.Target, args.User, AudioParams.Default.WithVolume(-6));

        var sound = step.Digging ? DiggingSound : CompOrNull<VgSurgeryToolComponent>(args.Tool)?.Sound;
        _audio.PlayPredicted(sound, args.Target, args.User);
    }

    private void OnDoAfter(Entity<VgBodyComponent> ent, ref VgSurgeryDoAfterEvent ev)
    {
        if (ev.Handled || ev.Used is not { } tool || !_proto.TryIndex<VgSurgeryStepPrototype>(ev.Step, out var proto))
            return;

        ev.Handled = true;

        // The tool's gone (used up or destroyed): nothing to finish or slip with.
        if (TerminatingOrDeleted(tool))
            return;

        var step = proto.Step;
        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(ent).Id, GetNetEntity(tool).Id, SaltEnd);
        var args = MakeArgs(ent, ev.User, tool, ev.Zone, random);
        args.Organ = ev.Organ;
        _body.BeginOperation(ent, ev.User);

        // vg13: the tool has to still be right, and the surgeon still aiming where they started.
        var quality = ToolQuality(step, args);
        var squirm = ev.Squirming ? 1 : 0;
        var clumsy = HasComp<Content.Shared.Clumsy.Components.ClumsyGrabStatusEffectComponent>(ev.User) && random.Prob(50) ? 1 : 0;
        var success = !ev.Cancelled && !ev.Doomed && quality > 0 &&
                      random.Prob(quality / (squirm + clumsy + 1)) &&
                      _combat.GetZone(ev.User) == ev.Zone;

        // The step's own checks may have stopped holding (the limb came off meanwhile).
        if (args.Limb == null)
            return;

        if (success)
        {
            step.End(args);
        }
        else
        {
            if (ev.Squirming)
            {
                _popup.Self(ev.User, Loc.GetString("vg-surgery-squirming"), ev.User);
                _body.ScreamPredicted(ent, ev.User);
            }

            step.Fail(args);
        }

        Dirty(ent);
    }

    // Helpers for the steps.

    /// <summary>
    ///     vg13 user.visible_message(others, self).
    /// </summary>
    public void Visible(VgSurgeryArgs args, string others, string self)
    {
        _popup.Visible(args.User, others, self, args.User, PopupType.Medium);
    }

    /// <summary>
    ///     vg13 to_chat(user, message).
    /// </summary>
    public void Self(VgSurgeryArgs args, string message)
    {
        _popup.Self(args.User, message, args.User, PopupType.Small);
    }

    /// <summary>
    ///     vg13 target.custom_pain(message, 1, scream = TRUE).
    /// </summary>
    public void Pain(VgSurgeryArgs args, string message)
    {
        if (!_mobState.IsAlive(args.Target) || _status.IsParalysed(args.Target) || _species.Get(args.Target)?.NoPain == true)
            return;

        _status.CustomPain(args.Target.Owner, message, args.User, true);
        _body.ScreamPredicted(args.Target, args.User);
    }

    /// <summary>
    ///     vg13 check_anesthesia(): asleep, unconscious, past feeling pain, or just toughing it out (25%).
    /// </summary>
    public bool Anesthetised(VgSurgeryArgs args)
    {
        var target = args.Target.Owner;
        if (_status.IsAsleep(target) || _status.IsParalysed(target) || !_mobState.IsAlive(target))
            return true;

        if (_species.Get(target)?.NoPain == true)
            return true;

        return args.Random.Prob(25);
    }

    /// <summary>
    ///     vg13 is_hot().
    /// </summary>
    public bool IsHot(EntityUid tool)
    {
        if (CompOrNull<VgSurgeryToolComponent>(tool)?.Hot == true)
            return true;

        var ev = new IsHotEvent();
        RaiseLocalEvent(tool, ev);
        return ev.IsHot;
    }

    /// <summary>
    ///     vg13 is_sharp(): it cuts.
    /// </summary>
    /// <summary>
    ///     vg13 bloody_hands(target): the surgeon's hands (or gloves) only.
    /// </summary>
    public void BloodyHands(VgSurgeryArgs args)
    {
        if (_net.IsServer)
            _body.SurgeryBlood(args.Target, args.User, null, false);
    }

    public void InjectIntoBlood(EntityUid uid, string reagent, float amount)
    {
        _body.InjectIntoBlood(uid, reagent, amount);
    }

    public bool IsSharp(EntityUid tool)
    {
        // vg13 laser scalpel: sharpness 1.5 with a hot edge, 0 in cautery mode; its damage is fire.
        if (TryComp<VgLaserScalpelComponent>(tool, out var laser))
            return !laser.CauteryMode;

        // SS14's slashing and piercing damage carry vg13 sharpness once translated.
        return CompOrNull<Content.Shared.Weapons.Melee.MeleeWeaponComponent>(tool)?.Damage.VgSharpness > 0;
    }

    /// <summary>
    ///     Strings for steps: the user and target as vg13's messages name them, and the limb.
    /// </summary>
    public (string, object)[] MessageArgs(VgSurgeryArgs args)
    {
        return new (string, object)[]
        {
            ("user", Identity.Entity(args.User, EntityManager)),
            ("target", Identity.Entity(args.Target, EntityManager)),
            ("limb", args.Limb is { } limb ? Loc.GetString(limb.Name) : string.Empty),
            ("tool", args.Tool),
        };
    }
}
