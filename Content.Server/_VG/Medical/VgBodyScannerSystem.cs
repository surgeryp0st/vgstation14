using Content.Server._VG.VGUI;
using System.Text;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Life;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Status;
using Content.Shared._VG.VGUI;
using Content.Shared.ActionBlocker;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.Forensics.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Paper;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Speech;
using Content.Shared.Temperature.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VG.Medical;

/// <summary>
///     vg13 /obj/machinery/bodyscanner: getting people in and out, the X-ray limiter, and format_occupant_data().
/// </summary>
public sealed class VgBodyScannerSystem : SharedVgBodyScannerSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private Robust.Shared.Prototypes.IPrototypeManager _proto = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private PowerStateSystem _powerState = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgRadiationSystem _radiation = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private const float T0C = 273.15f;
    private const float MaxHealth = 100;
    private const float BloodVolumeMax = 560;

    // vg13 INFECTION_LEVEL_ONE, _TWO and _THREE.
    private const float InfectionOne = 100;
    private const float InfectionTwo = 500;
    private const float InfectionThree = 1000;

    /// <summary>
    ///     vg13 known_implants: chem, death alarm, loyalty and tracking implants are named; anything else is "Unknown
    ///     body present".
    /// </summary>
    private static readonly HashSet<string> KnownImplants = new()
    {
        "VgChemImplant", "VgDeathAlarmImplant", "MindShieldImplant", "TrackingImplant",
    };

    /// <summary>
    ///     vg13 organs_to_list: the organs reported "Not Found" when missing.
    /// </summary>
    private static readonly string[] ListedOrgans =
    {
        VgOrgans.Lungs, VgOrgans.Liver, VgOrgans.Kidneys, VgOrgans.Brain, VgOrgans.Appendix, VgOrgans.Eyes,
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgBodyScannerComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgBodyScannerComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgBodyScannerComponent, ListenEvent>(OnListen);
        SubscribeLocalEvent<VgBodyScannerComponent, EntityTerminatingEvent>(OnTerminating);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgBodyScannerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;

            comp.NextProcess = now + comp.ProcessInterval;
            // vg13 process(): an emagged scanner irradiates whoever's inside.
            if (comp.Emagged && Occupant(uid) is { } occupant && _power.IsPowered(uid))
                _radiation.Add(occupant, comp.EmagRadiation);
        }
    }

    protected override void UpdateOccupied(Entity<VgBodyScannerComponent> ent)
    {
        base.UpdateOccupied(ent);

        var occupied = Occupant(ent) != null;
        if (HasComp<PowerStateComponent>(ent))
            _powerState.SetWorkingState(ent.Owner, occupied);
        if (_light.TryGetLight(ent, out var light))
            _light.SetEnabled(ent, occupied && _power.IsPowered(ent.Owner), light);
        if (!occupied)
            _ui.CloseUi(ent.Owner, VgUiKey.Key);
    }

    /// <summary>
    ///     vg13 Destroy(): everyone inside is put out first.
    /// </summary>
    private void OnTerminating(Entity<VgBodyScannerComponent> ent, ref EntityTerminatingEvent args)
    {
        Containers.EmptyContainer(Slot(ent), force: true);
    }

    #region Getting in and out

    /// <summary>
    ///     vg13 MouseDropTo(): someone dragged onto the scanner is put in it.
    /// </summary>
    protected override void MouseDropTo(Entity<VgBodyScannerComponent> ent, EntityUid target, EntityUid user)
    {
        if (!_interaction.InRangeUnobstructed(user, target) || !_interaction.InRangeUnobstructed(user, ent.Owner) ||
            !_actionBlocker.CanInteract(user, ent) || Containers.IsEntityInContainer(target) || Transform(target).Anchored)
        {
            return;
        }

        if (!HasComp<HandsComponent>(user))
        {
            Chat(user, Loc.GetString("vg-body-scanner-no-dexterity"));
            return;
        }

        if (Occupant(ent) != null)
        {
            Chat(user, Loc.GetString("vg-body-scanner-occupied", ("scanner", Name(ent))));
            return;
        }

        _grab.Release(user);
        var message = target == user
            ? Loc.GetString("vg-body-scanner-climbs-in", ("user", Who(user)), ("scanner", Name(ent)))
            : Loc.GetString("vg-body-scanner-places", ("user", Who(user)), ("target", Who(target)), ("scanner", Name(ent)));
        _vgPopup.Visible(ent, VgHtml.ToMarkup(message), null, null);
        Insert(ent, target);
    }

    /// <summary>
    ///     vg13 attackby() with a grab: who you're holding goes in.
    /// </summary>
    protected override void InsertGrabbed(Entity<VgBodyScannerComponent> ent, EntityUid user, Entity<VgGrabItemComponent> grab)
    {
        if (!Fits(grab.Comp.Victim))
            return;

        if (Occupant(ent) != null)
        {
            Chat(user, Loc.GetString("vg-body-scanner-occupied", ("scanner", Name(ent))));
            return;
        }

        var victim = grab.Comp.Victim;
        _grab.Release(grab.Comp.Grabber);
        Insert(ent, victim);
    }

    /// <summary>
    ///     vg13 verb/move_inside().
    /// </summary>
    protected override void MoveInside(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
        if (!_mobState.IsAlive(user) || _status.IsParalysed(user) || Containers.IsEntityInContainer(user))
            return;

        if (Occupant(ent) != null)
        {
            Chat(user, Loc.GetString("vg-body-scanner-occupied", ("scanner", Name(ent))));
            return;
        }

        _grab.Release(user);
        Insert(ent, user);
    }

    /// <summary>
    ///     vg13 verb/eject().
    /// </summary>
    protected override void EjectVerb(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
        if (!_mobState.IsAlive(user) || _status.IsParalysed(user))
            return;

        GoOut(ent);
    }

    /// <summary>
    ///     vg13 relaymove(): moving inside gets you out, if you're conscious.
    /// </summary>
    protected override void RelayMove(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
        if (!_mobState.IsAlive(user) || _status.IsParalysed(user) || _status.IsAsleep(user))
            return;

        GoOut(ent);
    }

    private void Insert(Entity<VgBodyScannerComponent> ent, EntityUid target)
    {
        Containers.Insert(target, Slot(ent));
    }

    /// <summary>
    ///     vg13 go_out().
    /// </summary>
    public void GoOut(Entity<VgBodyScannerComponent> ent)
    {
        Containers.EmptyContainer(Slot(ent), force: true);
    }

    protected override void EmagMessage(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
        var scanner = Name(ent);
        if (ent.Comp.Emagged)
        {
            Chat(user, Loc.GetString("vg-body-scanner-emag-off", ("scanner", scanner)));
            Chat(user, Loc.GetString("vg-body-scanner-emag-hum", ("scanner", scanner)));
        }
        else
        {
            Chat(user, Loc.GetString("vg-body-scanner-emag-on", ("scanner", scanner)));
            Chat(user, Loc.GetString("vg-body-scanner-emag-whine", ("scanner", scanner)));
        }
    }

    #endregion

    #region The scan

    /// <summary>
    ///     vg13 attack_hand(): the occupant's scan, in a window.
    /// </summary>
    protected override void Show(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
        if (!_power.IsPowered(ent.Owner))
            return;

        if (Occupant(ent) is not { } occupant || !HasComp<VgBodyComponent>(occupant))
        {
            Chat(user, Loc.GetString("vg-body-scanner-incompatible"));
            return;
        }

        if (user == occupant || !_actionBlocker.CanInteract(user, ent))
            return;

        _vgui.Open(ent, user);
    }

    /// <summary>The occupant's scan, redrawn with each update (vg13 drew it once, when opened).</summary>
    private void OnVgUiData(Entity<VgBodyScannerComponent> ent, ref VgUiDataEvent args)
    {
        args.Data = Occupant(ent) is { } occupant && HasComp<VgBodyComponent>(occupant)
            ? Report(occupant, ent.Comp.Scanning)
            : new VgBodyScannerState(string.Empty, new List<VgBodyScannerRow>(), string.Empty);
    }

    /// <summary>vg13 Topic()'s print link.</summary>
    private void OnVgUiAction(Entity<VgBodyScannerComponent> ent, ref VgUiActionEvent args)
    {
        if (args.Action != "print")
            return;
        var user = args.Actor;
        if (Occupant(ent) is not { } occupant)
        {
            Chat(user, Loc.GetString("vg-body-scanner-empty", ("scanner", Name(ent))));
            return;
        }

        if (!HasComp<VgBodyComponent>(occupant))
        {
            Chat(user, Loc.GetString("vg-body-scanner-cannot-scan", ("scanner", Name(ent))));
            return;
        }

        PrintDiagnostic(ent);
    }

    /// <summary>
    ///     vg13 Hear(): an advanced scanner prints when someone nearby says "print".
    /// </summary>
    private void OnListen(Entity<VgBodyScannerComponent> ent, ref ListenEvent args)
    {
        if (ent.Comp.Scanning < 3 || !args.Message.Contains("print", StringComparison.OrdinalIgnoreCase))
            return;

        if (Occupant(ent) is not { } occupant || !HasComp<VgBodyComponent>(occupant))
            return;

        PrintDiagnostic(ent);
    }

    /// <summary>
    ///     vg13 print_diagnostic(): the scan on paper.
    /// </summary>
    public EntityUid? PrintDiagnostic(Entity<VgBodyScannerComponent> ent)
    {
        if (Occupant(ent) is not { } occupant || !_power.IsPowered(ent.Owner))
            return null;

        _chat.TrySendInGameICMessage(ent, Loc.GetString("vg-body-scanner-outputting"), InGameICChatType.Speak, false,
            ignoreActionBlocker: true);
        _audio.PlayPvs(ent.Comp.PrintSound, ent);

        var paper = Spawn("Paper", Transform(ent).Coordinates);
        _metaData.SetEntityName(paper, Loc.GetString("vg-body-scanner-paper-name"));
        _paper.SetContent(paper, PaperText(Report(occupant, ent.Comp.Scanning)));
        return paper;
    }

    /// <summary>
    ///     The report as paper markup: the organ table becomes a line per organ.
    /// </summary>
    public static string PaperText(VgBodyScannerState report)
    {
        var html = new StringBuilder(report.Header);
        html.Append("<hr>");
        foreach (var row in report.Rows)
        {
            html.Append($"<b>{row.Organ}</b> - {row.Burn} - {row.Brute} - {row.Other}<br>");
        }

        html.Append(report.Footer);
        return VgHtml.ToMarkup(html.ToString().Replace("<hr>", "<br>").Replace("<HR>", "<br>"));
    }

    /// <summary>
    ///     vg13 get_occupant_data() and format_occupant_data().
    /// </summary>
    public VgBodyScannerState Report(EntityUid target, int efficiency)
    {
        var body = Comp<VgBodyComponent>(target);
        var damage = _damageable.GetAllDamage(target).DamageDict;
        var brute = damage.GetValueOrDefault("Brute").Float();
        var burn = damage.GetValueOrDefault("Burn").Float();
        var oxygen = damage.GetValueOrDefault("Oxygen").Float();
        var toxin = damage.GetValueOrDefault("Toxin").Float();
        var clone = damage.GetValueOrDefault("Clone").Float();
        var halloss = CompOrNull<VgStatusComponent>(target)?.Halloss ?? 0;
        var health = MaxHealth - oxygen - toxin - burn - brute - clone - halloss;

        string stat;
        if (_mobState.IsDead(target))
            stat = "vg-body-scanner-dead";
        else if (_mobState.IsCritical(target) || _status.IsParalysed(target) || _status.IsAsleep(target))
            stat = "vg-body-scanner-unconscious";
        else
            stat = "vg-body-scanner-conscious";

        var radiation = CompOrNull<VgRadiationComponent>(target);
        var rads = radiation?.Radiation ?? 0;
        var radTick = radiation?.RadTick ?? 0;

        var paralysedUntil = CompOrNull<VgStatusComponent>(target)?.ParalysedUntil ?? TimeSpan.Zero;
        var paralysis = paralysedUntil > _timing.CurTime
            ? (int) Math.Ceiling((paralysedUntil - _timing.CurTime) / VgStatusSystem.LifeTick)
            : 0;

        var kelvin = CompOrNull<TemperatureComponent>(target)?.Temperature ?? 310.055f;

        var h = new StringBuilder();
        h.Append(Loc.GetString("vg-body-scanner-time", ("time", VgTime.WorldTimeText(_ticker.RoundDuration()))));
        h.Append(Loc.GetString("vg-body-scanner-statistics"));
        h.Append(Loc.GetString("vg-body-scanner-health", ("colour", health > 50 ? "blue" : "red"), ("health", Num(health)),
            ("stat", Loc.GetString(stat))));
        h.Append(Loc.GetString("vg-body-scanner-brute", ("colour", Under(brute, 60)), ("amount", Num(brute))));
        h.Append(Loc.GetString("vg-body-scanner-oxygen", ("colour", Under(oxygen, 60)), ("amount", Num(oxygen))));
        h.Append(Loc.GetString("vg-body-scanner-toxin", ("colour", Under(toxin, 60)), ("amount", Num(toxin))));
        h.Append(Loc.GetString("vg-body-scanner-burn", ("colour", Under(burn, 60)), ("amount", Num(burn))));
        h.Append(Loc.GetString("vg-body-scanner-radiation", ("colour", Under(rads, 10)), ("amount", Num(rads))));
        if (radTick > 0)
        {
            h.Append(Loc.GetString("vg-body-scanner-radiation-sickness", ("tick", radTick),
                ("stage", Loc.GetString(RadStage(radTick)))));
        }

        h.Append(Loc.GetString("vg-body-scanner-clone", ("colour", Under(clone, 1)), ("amount", Num(clone))));
        h.Append(Loc.GetString("vg-body-scanner-brain", ("colour", Under(body.BrainLoss, 1)), ("amount", Num(body.BrainLoss))));
        // vg13 divides Life() ticks by 4 for "seconds".
        h.Append(Loc.GetString("vg-body-scanner-paralysis", ("paralysis", paralysis),
            ("seconds", Num(MathF.Floor(paralysis / 4f + 0.5f)))));
        h.Append(Loc.GetString("vg-body-scanner-temperature", ("celsius", Num(kelvin - T0C)),
            ("fahrenheit", Num(kelvin * 1.8f - 459.67f))));

        var blood = 0f;
        var chems = new List<(string Id, float Amount, string Name)>();
        if (TryComp<BloodstreamComponent>(target, out var bloodstream))
        {
            if (body.HasBlood)
                blood = _bloodstream.GetBloodLevel((target, bloodstream)) * BloodVolumeMax;

            if (_solutions.TryGetSolution(target, bloodstream.BloodSolutionName, out _, out var solution))
            {
                foreach (var quantity in solution.Contents)
                {
                    var id = quantity.Reagent.Prototype;
                    if (!_proto.TryIndex<Content.Shared.Chemistry.Reagent.ReagentPrototype>(id, out var proto))
                        continue;

                    chems.Add((id, quantity.Quantity.Float(), proto.LocalizedName));
                }
            }
        }

        float Amount(string id)
        {
            var total = 0f;
            foreach (var chem in chems)
            {
                if (chem.Id == id)
                    total += chem.Amount;
            }

            return total;
        }

        h.Append(Loc.GetString("vg-body-scanner-blood", ("colour", blood > 448 ? "blue" : "red"),
            ("percent", Num(blood * 100 / BloodVolumeMax)), ("amount", Num(blood))));
        h.Append(Loc.GetString("vg-body-scanner-dna", ("dna", VgHtml.Escape(CompOrNull<DnaComponent>(target)?.DNA ?? ""))));
        h.Append(Loc.GetString("vg-body-scanner-fingerprint",
            ("fingerprint", VgHtml.Escape(CompOrNull<FingerprintComponent>(target)?.Fingerprint ?? ""))));

        var dermaline = Amount("dermaline");
        var bicaridine = Amount("bicaridine");
        var dexalin = Amount("dexalin");
        h.Append(Loc.GetString("vg-body-scanner-inaprovaline", ("amount", Num(Amount("inaprovaline")))));
        h.Append(Loc.GetString("vg-body-scanner-soporific", ("amount", Num(Amount("stoxin")))));
        h.Append(Loc.GetString("vg-body-scanner-dermaline", ("colour", dermaline < 30 ? "black" : "red"), ("amount", Num(dermaline))));
        h.Append(Loc.GetString("vg-body-scanner-bicaridine", ("colour", bicaridine < 30 ? "black" : "red"), ("amount", Num(bicaridine))));
        h.Append(Loc.GetString("vg-body-scanner-dexalin", ("colour", dexalin < 30 ? "black" : "red"), ("amount", Num(dexalin))));

        if (efficiency > 2)
        {
            foreach (var chem in chems)
            {
                if (chem.Id is "Blood" or "inaprovaline" or "stoxin" or "dermaline" or "bicaridine" or "dexalin")
                    continue;

                h.Append(Loc.GetString("vg-body-scanner-chemical", ("amount", Num(chem.Amount)), ("name", VgHtml.Escape(chem.Name))));
            }
        }

        return new VgBodyScannerState(h.ToString(), Organs(target, body), string.Empty);
    }

    /// <summary>
    ///     vg13's organ table: the limbs, then the internal organs.
    /// </summary>
    private List<VgBodyScannerRow> Organs(EntityUid target, VgBodyComponent body)
    {
        var rows = new List<VgBodyScannerRow>();
        var lungsRuptured = body.Organs.TryGetValue(VgOrgans.Lungs, out var lungs) && lungs.IsBruised;

        foreach (var limb in body.Limbs.Values)
        {
            var name = VgHtml.Escape(Loc.GetString(limb.Name));
            if ((limb.Status & VgLimbStatus.Destroyed) != 0)
            {
                rows.Add(new VgBodyScannerRow(name, "-", "-", Loc.GetString("vg-body-scanner-not-found")));
                continue;
            }

            var broken = (limb.Status & VgLimbStatus.Broken) != 0 ? $"{VgHtml.Escape(limb.BrokenDescription)}:" : "";
            var open = limb.Open > 0 ? Loc.GetString("vg-body-scanner-open") : "";
            var infected = LimbInfection(limb.GermLevel) is { } infection ? Loc.GetString(infection) : "";

            var implants = new StringBuilder();
            var unknown = 0;
            foreach (var implant in _body.ImplantsIn(target, limb))
            {
                if (MetaData(implant).EntityPrototype?.ID is { } id && KnownImplants.Contains(id))
                    implants.Append(Loc.GetString("vg-body-scanner-implanted", ("implant", VgHtml.Escape(base.Name(implant)))));
                else
                    unknown++;
            }

            if (unknown > 0 || _body.HiddenItem(target, limb) != null)
                implants.Append(Loc.GetString("vg-body-scanner-unknown-body"));

            if (broken == "" && open == "" && infected == "" && implants.Length == 0)
                broken = Loc.GetString("vg-body-scanner-none");

            var other = new StringBuilder();
            if (limb.IsRobotic)
                other.Append(Loc.GetString("vg-body-scanner-prosthetic"));
            if ((limb.Status & VgLimbStatus.Bleeding) != 0)
                other.Append(Loc.GetString("vg-body-scanner-bleeding"));
            other.Append(broken);
            if ((limb.Status & VgLimbStatus.Splinted) != 0)
                other.Append(Loc.GetString("vg-body-scanner-splinted"));
            other.Append(open).Append(infected).Append(implants);
            if (limb.Wounds.Exists(_body.IsInternal))
                other.Append(Loc.GetString("vg-body-scanner-internal-bleeding"));
            if (limb.Id == VgLimbs.Chest && lungsRuptured)
                other.Append(Loc.GetString("vg-body-scanner-lung-ruptured"));

            rows.Add(new VgBodyScannerRow(name, Num(limb.BurnDamage), Num(limb.BruteDamage), other.ToString()));
        }

        foreach (var (id, organ) in body.Organs)
        {
            var name = VgHtml.Escape(Loc.GetString(organ.Name));
            if (organ.CutAway)
            {
                rows.Add(new VgBodyScannerRow(name, "-", "-", Loc.GetString("vg-body-scanner-detached")));
                continue;
            }

            var mech = organ.Robotic switch
            {
                1 => Loc.GetString("vg-body-scanner-assisted"),
                2 => Loc.GetString("vg-body-scanner-mechanical"),
                _ => "",
            };
            rows.Add(new VgBodyScannerRow(name, Loc.GetString("vg-body-scanner-na"), Num(organ.Damage),
                Loc.GetString(OrganInfection(organ.GermLevel)) + mech));
        }

        foreach (var id in ListedOrgans)
        {
            if (!body.Organs.ContainsKey(id))
                rows.Add(new VgBodyScannerRow(Loc.GetString($"vg-body-scanner-organ-{id}"), "-", "-", Loc.GetString("vg-body-scanner-not-found")));
        }

        return rows;
    }

    /// <summary>
    ///     vg13's limb germ levels. DM's switch ranges are inclusive and the first match wins, which leaves 901-999
    ///     without a word.
    /// </summary>
    private static string? LimbInfection(float germs)
    {
        return germs switch
        {
            >= InfectionOne and <= InfectionOne + 200 => "vg-body-scanner-infection-mild",
            >= InfectionOne + 200 and <= InfectionOne + 300 => "vg-body-scanner-infection-mild-plus",
            >= InfectionOne + 300 and <= InfectionOne + 400 => "vg-body-scanner-infection-mild-plus-plus",
            >= InfectionTwo and <= InfectionTwo + 200 => "vg-body-scanner-infection-acute",
            >= InfectionTwo + 200 and <= InfectionTwo + 300 => "vg-body-scanner-infection-acute-plus",
            >= InfectionTwo + 300 and <= InfectionTwo + 400 => "vg-body-scanner-infection-acute-plus-plus",
            >= InfectionThree => "vg-body-scanner-infection-septic",
            _ => null,
        };
    }

    /// <summary>
    ///     vg13's organ germ levels, which start at 1 and stop at Acute Infection++.
    /// </summary>
    private static string OrganInfection(float germs)
    {
        return germs switch
        {
            >= 1 and <= InfectionOne + 200 => "vg-body-scanner-infection-mild",
            >= InfectionOne + 200 and <= InfectionOne + 300 => "vg-body-scanner-infection-mild-plus",
            >= InfectionOne + 300 and <= InfectionOne + 400 => "vg-body-scanner-infection-mild-plus-plus",
            >= InfectionTwo and <= InfectionTwo + 200 => "vg-body-scanner-infection-acute",
            >= InfectionTwo + 200 and <= InfectionTwo + 300 => "vg-body-scanner-infection-acute-plus",
            >= InfectionTwo + 300 => "vg-body-scanner-infection-acute-plus-plus",
            _ => "vg-body-scanner-infection-none",
        };
    }

    /// <summary>
    ///     vg13 get_rad_stage().
    /// </summary>
    private static string RadStage(int radTick)
    {
        return radTick switch
        {
            <= 0 => "vg-body-scanner-rad-na",
            <= 100 => "vg-body-scanner-rad-early",
            <= 200 => "vg-body-scanner-rad-light",
            <= 300 => "vg-body-scanner-rad-minor",
            <= 400 => "vg-body-scanner-rad-advanced",
            <= 500 => "vg-body-scanner-rad-critical",
            <= 600 => "vg-body-scanner-rad-deadly",
            _ => "vg-body-scanner-rad-fatal",
        };
    }

    #endregion

    private static string Under(float amount, float limit)
    {
        return amount < limit ? "blue" : "red";
    }

    private static string Num(float value)
    {
        return VgHealthAnalyzerSystem.Num(value);
    }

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
