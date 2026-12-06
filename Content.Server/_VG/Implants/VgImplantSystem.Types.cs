using System.Linq;
using Content.Server._VG.Explosion;
using Robust.Shared.Random;
using Content.Server.Administration.Logs;
using Content.Server.Radio.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Implants;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Status;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Database;
using Content.Shared.Gibbing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Mobs;
using Content.Shared.Pinpointer;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Content.Shared.Trigger;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._VG.Implants;

public sealed partial class VgImplantSystem
{
    [Dependency] private VgExplosionSystem _vgExplosion = default!;
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgNutritionSystem _nutrition = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedVgBodySystem _vgBody = default!;
    [Dependency] private Robust.Shared.Prototypes.IPrototypeManager _proto = default!;

    /// <summary>
    ///     vg13 Hear(): the code phrase works within sight of the implant.
    /// </summary>
    private const float ExplosivePhraseRange = 7f;

    private const string Methylin = "methylin";

    private void InitializeTypes()
    {
        SubscribeLocalEvent<VgExplosiveImplantComponent, ImplantImplantedEvent>(OnExplosiveImplanted);
        SubscribeLocalEvent<VgExplosiveImplantComponent, ImplantRemovedEvent>(OnExplosiveRemoved);
        SubscribeLocalEvent<VgExplosiveImplantComponent, ListenEvent>(OnExplosiveHeard);
        SubscribeLocalEvent<VgExplosiveImplantComponent, TriggerEvent>(OnExplosiveTrigger);
        SubscribeLocalEvent<VgExplosiveImplantComponent, VgImplantActivateEvent>(OnExplosiveActivate);
        SubscribeLocalEvent<VgExplosiveImplantComponent, VgImplantEmpEvent>(OnExplosiveEmp);

        SubscribeLocalEvent<VgChemImplantComponent, TriggerEvent>(OnChemTrigger);
        SubscribeLocalEvent<VgChemImplantComponent, VgImplantEmpEvent>(OnChemEmp);

        SubscribeLocalEvent<VgDeathAlarmComponent, ImplantImplantedEvent>(OnDeathAlarmImplanted);
        SubscribeLocalEvent<VgDeathAlarmComponent, ImplantRelayEvent<MobStateChangedEvent>>(OnDeathAlarmMobState);
        SubscribeLocalEvent<VgDeathAlarmComponent, VgImplantActivateEvent>(OnDeathAlarmActivate);
        SubscribeLocalEvent<VgDeathAlarmComponent, VgImplantEmpEvent>(OnDeathAlarmEmp);

        SubscribeLocalEvent<VgPaxImplantComponent, ImplantImplantedEvent>(OnPaxImplanted);
        SubscribeLocalEvent<VgPaxImplantComponent, ImplantRemovedEvent>(OnPaxRemoved);

        SubscribeLocalEvent<VgHolyImplantComponent, ImplantImplantedEvent>(OnHolyImplanted);

        SubscribeLocalEvent<VgAdrenalinImplantComponent, TriggerEvent>(OnAdrenalinTrigger);

        SubscribeLocalEvent<VgCompressedImplantComponent, TriggerEvent>(OnCompressedTrigger);
        SubscribeLocalEvent<VgCompressedImplantComponent, VgImplantActivateEvent>(OnCompressedActivate);

        SubscribeLocalEvent<VgOpenUplinkOnTriggerComponent, TriggerEvent>(OnUplinkTrigger);
        SubscribeLocalEvent<VgOpenUplinkOnTriggerComponent, VgImplantActivateEvent>(OnUplinkActivate);
    }

    #region Explosive

    /// <summary>
    ///     vg13 explosive implanted(): whoever implants it picks the code phrase.
    /// </summary>
    private void OnExplosiveImplanted(Entity<VgExplosiveImplantComponent> ent, ref ImplantImplantedEvent args)
    {
        if (ent.Comp.Nuclear || !Works(CompOrNull<VgImplantComponent>(ent)))
            return;

        EnsureComp<ActiveListenerComponent>(ent).Range = ExplosivePhraseRange;

        var host = args.Implanted;
        if (CompOrNull<VgImplantComponent>(ent)?.Implanter is not { } user ||
            !TryComp<ActorComponent>(user, out var actor))
        {
            return;
        }

        _dialog.OpenDialog<string>(actor.PlayerSession,
            Loc.GetString("vg-implant-explosive-phrase-title"),
            Loc.GetString("vg-implant-explosive-phrase-prompt"),
            phrase =>
            {
                phrase = SanitizePhrase(phrase);
                if (TerminatingOrDeleted(ent) || phrase.Length == 0)
                    return;

                ent.Comp.Phrase = phrase;
                var subject = user == host ? Loc.GetString("vg-implant-yourself") : Name(host);
                _vgPopup.Self(user,
                    Loc.GetString("vg-implant-explosive-howto", ("host", subject), ("phrase", phrase)),
                    null,
                    Content.Shared.Popups.PopupType.Medium);
                _adminLog.Add(LogType.Trigger, LogImpact.High,
                    $"{ToPrettyString(user):user} rigged {ToPrettyString(host):target} to explode on the phrase \"{phrase}\"");
            });
    }

    private void OnExplosiveRemoved(Entity<VgExplosiveImplantComponent> ent, ref ImplantRemovedEvent args)
    {
        RemCompDeferred<ActiveListenerComponent>(ent);
    }

    /// <summary>
    ///     vg13 sanitize_simple(phrase, list("'", "\"", ">", "<", "(", ")")).
    /// </summary>
    private static string SanitizePhrase(string text)
    {
        foreach (var c in "'\"><()")
            text = text.Replace(c.ToString(), string.Empty);

        return text;
    }

    private void OnExplosiveHeard(Entity<VgExplosiveImplantComponent> ent, ref ListenEvent args)
    {
        if (ent.Comp.Nuclear || ent.Comp.Phrase.Length == 0)
            return;

        if (SanitizePhrase(args.Message).Contains(ent.Comp.Phrase, StringComparison.OrdinalIgnoreCase))
            ExplosiveActivate(ent);
    }

    private void OnExplosiveTrigger(Entity<VgExplosiveImplantComponent> ent, ref TriggerEvent args)
    {
        ExplosiveActivate(ent);
        args.Handled = true;
    }

    private void OnExplosiveActivate(Entity<VgExplosiveImplantComponent> ent, ref VgImplantActivateEvent args)
    {
        ExplosiveActivate(ent);
        args.Handled = true;
    }

    /// <summary>
    ///     vg13 explosive activate(): the host is gibbed in a <c>explosion(T, 1, 3, 4)</c>.
    /// </summary>
    private void ExplosiveActivate(Entity<VgExplosiveImplantComponent> ent)
    {
        if (!Works(CompOrNull<VgImplantComponent>(ent)) || Host(ent) is not { } host)
            return;

        _adminLog.Add(LogType.Trigger, LogImpact.Extreme, $"Explosive implant triggered in {ToPrettyString(host):target}");
        var coords = _transform.GetMapCoordinates(host);
        QueueDel(ent);
        _gibbing.Gib(host);
        _vgExplosion.Explode(coords, ent.Comp.Devastation, ent.Comp.Heavy, ent.Comp.Light, host);
    }

    /// <summary>
    ///     vg13 explosive emp_act(1): 70% that something happens: half the time a small boom that takes the limb off,
    ///     otherwise it either goes off or melts. The nuclear operative one ignores EMPs.
    /// </summary>
    private void OnExplosiveEmp(Entity<VgExplosiveImplantComponent> ent, ref VgImplantEmpEvent args)
    {
        args.Handled = true;
        if (ent.Comp.Nuclear || !TryComp<VgImplantComponent>(ent, out var implant))
            return;

        StartMalfunction((ent, implant));
        if (!_random.Prob(0.7f))
            return;

        if (_random.Prob(0.5f))
        {
            SmallBoom(ent);
            return;
        }

        if (_random.Prob(0.5f))
            ExplosiveActivate(ent);
        else
            Meltdown((ent, implant));
    }

    /// <summary>
    ///     vg13 small_boom(): beeps, and 2.5 s later takes its limb off (or mangles the chest, groin or head) in a small
    ///     blast.
    /// </summary>
    private void SmallBoom(Entity<VgExplosiveImplantComponent> ent)
    {
        if (Host(ent) is not { } host)
            return;

        var limb = CompOrNull<VgInLimbComponent>(ent)?.Limb;
        var where = limb != null && TryComp<VgBodyComponent>(host, out var body) && body.Limbs.TryGetValue(limb, out var vgLimb)
            ? Loc.GetString("vg-implant-beeps-limb", ("host", host), ("limb", Loc.GetString(vgLimb.Name)))
            : Loc.GetString("vg-implant-beeps-host", ("host", host));
        _vgPopup.Visible(host, where, where, null);
        _audio.PlayPvs(new SoundPathSpecifier("/Audio/_VG/Items/countdown.ogg"), host,
            AudioParams.Default.WithVolume(-2f).WithVariation(0.1f));

        var countdown = EnsureComp<VgImplantCountdownComponent>(ent);
        countdown.At = _timing.CurTime + TimeSpan.FromSeconds(2.5);
        countdown.SmallBoom = true;
    }

    public void SmallBoomGoesOff(EntityUid implant)
    {
        if (Host(implant) is not { } host)
            return;

        if (CompOrNull<VgInLimbComponent>(implant)?.Limb is { } limbId && TryComp<VgBodyComponent>(host, out var body) &&
            body.Limbs.TryGetValue(limbId, out var limb))
        {
            if (limbId is VgLimbs.Chest or VgLimbs.Groin or VgLimbs.Head)
                _vgBody.AddWound((host, body), limb, Content.Shared._VG.Body.VgWoundType.Bruise, 60);
            else
                _vgBody.DropLimb((host, body), limb, force: true);
        }

        _vgExplosion.Explode(_transform.GetMapCoordinates(host), 0, 0, 2, host);
        QueueDel(implant);
    }

    #endregion

    #region Chemical

    private void OnChemTrigger(Entity<VgChemImplantComponent> ent, ref TriggerEvent args)
    {
        args.Handled = true;
        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution))
            ChemActivate(ent, solution.Volume.Float());
    }

    /// <summary>
    ///     vg13 chem activate(cause): that many units go into the host.
    /// </summary>
    private void ChemActivate(Entity<VgChemImplantComponent> ent, float amount)
    {
        if (amount <= 0 || !Works(CompOrNull<VgImplantComponent>(ent)) || Host(ent) is not { } host ||
            !_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _))
        {
            return;
        }

        var injected = _solutions.SplitSolution(soln.Value, amount);
        if (TryComp<BloodstreamComponent>(host, out var bloodstream))
            _bloodstream.TryAddToBloodstream((host, bloodstream), injected);

        _vgPopup.Self(host, Loc.GetString("vg-implant-chem-beep"), null, Content.Shared.Popups.PopupType.Medium);
        if (soln.Value.Comp.Solution.Volume > 0)
            return;

        _vgPopup.Self(host, Loc.GetString("vg-implant-chem-click"), null, Content.Shared.Popups.PopupType.Medium);
        QueueDel(ent);
    }

    /// <summary>
    ///     vg13 chem emp_act(1): 60% to let 20 units go.
    /// </summary>
    private void OnChemEmp(Entity<VgChemImplantComponent> ent, ref VgImplantEmpEvent args)
    {
        args.Handled = true;
        if (TryComp<VgImplantComponent>(ent, out var implant))
            StartMalfunction((ent, implant));

        if (_random.Prob(0.6f))
            ChemActivateIgnoringMalfunction(ent, 20);
    }

    private void ChemActivateIgnoringMalfunction(Entity<VgChemImplantComponent> ent, float amount)
    {
        // vg13 activate() only refuses permanently broken implants.
        ChemActivate(ent, amount);
    }

    #endregion

    #region Death alarm

    private void OnDeathAlarmImplanted(Entity<VgDeathAlarmComponent> ent, ref ImplantImplantedEvent args)
    {
        ent.Comp.MobName = Name(args.Implanted);
        ent.Comp.Done = false;
    }

    private void OnDeathAlarmMobState(Entity<VgDeathAlarmComponent> ent, ref ImplantRelayEvent<MobStateChangedEvent> args)
    {
        if (args.Args.NewMobState == MobState.Dead && !ent.Comp.Done)
            DeathAlarm(ent, "death");
    }

    private void OnDeathAlarmActivate(Entity<VgDeathAlarmComponent> ent, ref VgImplantActivateEvent args)
    {
        DeathAlarm(ent, null);
        args.Handled = true;
    }

    /// <summary>
    ///     vg13 death alarm emp_act(): shouts that its host died (maybe somewhere else), then 40% it melts, otherwise it
    ///     quietly dies.
    /// </summary>
    private void OnDeathAlarmEmp(Entity<VgDeathAlarmComponent> ent, ref VgImplantEmpEvent args)
    {
        args.Handled = true;
        if (!TryComp<VgImplantComponent>(ent, out var implant))
            return;

        DeathAlarm(ent, "emp");
        if (_random.Prob(0.4f))
        {
            Meltdown((ent, implant));
            return;
        }

        implant.Malfunction = VgImplantMalfunction.Permanent;
        Dirty(ent, implant);
        ent.Comp.Done = true;
    }

    /// <summary>
    ///     vg13 death alarm activate(cause): "[mobname] has died in [area]!" on the common channel.
    /// </summary>
    private void DeathAlarm(Entity<VgDeathAlarmComponent> ent, string? cause)
    {
        if (!Works(CompOrNull<VgImplantComponent>(ent)))
            return;

        var where = Host(ent) ?? ent.Owner;
        var place = _navMap.GetNearestBeaconString(where, onlyName: true);
        string message;
        switch (cause)
        {
            case "death":
                message = Loc.GetString("vg-implant-death-alarm", ("name", ent.Comp.MobName), ("place", place));
                ent.Comp.Done = true;
                break;
            case "emp":
                if (_random.Prob(0.5f) && RandomBeacon() is { } random)
                    place = random;
                message = Loc.GetString("vg-implant-death-alarm", ("name", ent.Comp.MobName), ("place", place));
                break;
            default:
                message = Loc.GetString("vg-implant-death-alarm-broken", ("name", ent.Comp.MobName));
                ent.Comp.Done = true;
                break;
        }

        _meta.SetEntityName(ent, Loc.GetString("vg-implant-death-alarm-name", ("name", ent.Comp.MobName)));
        _radio.SendRadioMessage(ent, message, _proto.Index(SharedChatSystem.CommonChannel), ent);
    }

    /// <summary>
    ///     vg13 <c>pick(teleportlocs)</c>: somewhere on the station.
    /// </summary>
    private string? RandomBeacon()
    {
        var names = new List<string>();
        var query = EntityQueryEnumerator<NavMapComponent>();
        while (query.MoveNext(out var navMap))
        {
            foreach (var beacon in navMap.Beacons.Values)
                names.Add(beacon.Text);
        }

        return names.Count == 0 ? null : _random.Pick(names);
    }

    #endregion

    #region Pax

    private void OnPaxImplanted(Entity<VgPaxImplantComponent> ent, ref ImplantImplantedEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime;
    }

    private void OnPaxRemoved(Entity<VgPaxImplantComponent> ent, ref ImplantRemovedEvent args)
    {
        RemComp<PacifiedComponent>(args.Implanted);
    }

    /// <summary>
    ///     vg13 peace process(): on vg13's 2 s object tick, the implant pacifies its host while it's fed and not held
    ///     back by 15 units of methylin, eating 0.15 nutrition.
    /// </summary>
    private void UpdatePax()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgPaxImplantComponent, VgImplantComponent>();
        while (query.MoveNext(out var uid, out var pax, out var implant))
        {
            if (now < pax.NextProcess || !Works(implant))
                continue;

            pax.NextProcess = now + TimeSpan.FromSeconds(2);
            if (Host(uid) is not { } host)
                continue;

            pax.Alive = true;
            var suppressed = _nutrition.GetNutrition(host) <= 0 || Methylin15(host);
            implant.Malfunction = suppressed ? VgImplantMalfunction.Temporary : VgImplantMalfunction.None;
            Dirty(uid, implant);

            if (!pax.Debounce && suppressed)
            {
                pax.Debounce = true;
                _vgPopup.Self(host, Loc.GetString("vg-implant-pax-suppressed", ("implant", uid)), null);
            }

            if (pax.Debounce && !suppressed)
            {
                pax.Debounce = false;
                _vgPopup.Self(host, Loc.GetString("vg-implant-pax-active", ("implant", uid)), null);
            }

            if (suppressed)
            {
                RemComp<PacifiedComponent>(host);
                continue;
            }

            EnsureComp<PacifiedComponent>(host);
            _nutrition.AddNutrition(host, -0.15f);
        }
    }

    private bool Methylin15(EntityUid host)
    {
        if (!TryComp<BloodstreamComponent>(host, out var bloodstream) ||
            !_solutions.ResolveSolution(host, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            return false;
        }

        return chemicals.GetTotalPrototypeQuantity(Methylin) >= 15;
    }

    #endregion

    /// <summary>
    ///     vg13 holy implanted(): four chants at once, for the host's ears only.
    /// </summary>
    private void OnHolyImplanted(Entity<VgHolyImplantComponent> ent, ref ImplantImplantedEvent args)
    {
        if (!TryComp<ActorComponent>(args.Implanted, out var actor))
            return;

        foreach (var chant in ent.Comp.Chants)
            _audio.PlayGlobal(chant, actor.PlayerSession);
    }

    /// <summary>
    ///     vg13 adrenalin trigger(): no more stuns, knockdowns or paralysis.
    /// </summary>
    private void OnAdrenalinTrigger(Entity<VgAdrenalinImplantComponent> ent, ref TriggerEvent args)
    {
        args.Handled = true;
        if (Host(ent) is { } host)
            _status.ClearStuns(host);
    }

    #region Compressed matter

    private void OnCompressedTrigger(Entity<VgCompressedImplantComponent> ent, ref TriggerEvent args)
    {
        args.Handled = true;
        Uncompress(ent, true);
    }

    private void OnCompressedActivate(Entity<VgCompressedImplantComponent> ent, ref VgImplantActivateEvent args)
    {
        args.Handled = true;
        Uncompress(ent, false);
    }

    /// <summary>
    ///     vg13 compressed trigger()/activate(): the item comes out into the host's hands and the implant is used up.
    /// </summary>
    private void Uncompress(Entity<VgCompressedImplantComponent> ent, bool message)
    {
        if (!_containers.TryGetContainer(ent, VgCompressedImplantComponent.ContainerId, out var container) ||
            container.ContainedEntities.FirstOrDefault() is not { Valid: true } item)
        {
            return;
        }

        var host = Host(ent);
        if (message && host != null)
            _vgPopup.Self(host.Value, Loc.GetString("vg-implant-compressed-uncompresses", ("item", item)), null, Content.Shared.Popups.PopupType.Medium);

        _containers.Remove(item, container, force: true);
        if (host != null)
            _hands.PickupOrDrop(host.Value, item);

        QueueDel(ent);
    }

    #endregion

    #region Uplink

    private void OnUplinkTrigger(Entity<VgOpenUplinkOnTriggerComponent> ent, ref TriggerEvent args)
    {
        args.Handled = true;
        OpenUplink(ent);
    }

    private void OnUplinkActivate(Entity<VgOpenUplinkOnTriggerComponent> ent, ref VgImplantActivateEvent args)
    {
        args.Handled = true;
        OpenUplink(ent);
    }

    private void OpenUplink(EntityUid implant)
    {
        if (Host(implant) is not { } host)
            return;

        var ev = new OpenUplinkImplantEvent { Performer = host };
        RaiseLocalEvent(implant, (object) ev);
    }

    #endregion
}
