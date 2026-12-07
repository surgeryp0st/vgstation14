using System.Globalization;
using System.Text;
using Content.Shared.Body.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Clumsy.Components;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared._VG.Temperature;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Temperature.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Medical;

/// <summary>
///     vg13 healthanalyze() (scanners.dm): the patient's vitals, limb damage, brain, bones, blood and pulse, as vg13's
///     HTML in the user's chat.
/// </summary>
public sealed class VgHealthAnalyzerSystem : SharedVgHealthAnalyzerSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private Content.Server._VG.Disease.VgDiseaseSystem _disease = default!;

    private const float T0C = 273.15f;

    /// <summary>
    ///     vg13 maxHealth for a human.
    /// </summary>
    private const float MaxHealth = 100;

    /// <summary>
    ///     vg13 MOB_MINDBREAKER_HALLUCINATING: hallucinating this much, the analyzer just glows.
    /// </summary>
    private const float Hallucinating = 100;

    // vg13 blood levels, in vg13 units (560 is a full human).
    private const float BloodVolumeMax = 560;
    private const float BloodVolumeSafe = 501;
    private const float BloodVolumeOkay = 336;
    private const float BloodVolumeBad = 224;
    private const float BloodVolumeSurvive = 122;

    private static readonly string[] GlowColours = { "red", "green", "blue", "pink" };

    protected override void Scan(Entity<VgHealthAnalyzerComponent> ent, EntityUid user, EntityUid target)
    {
        if (_status.GetHallucination(user) >= Hallucinating)
        {
            var analyzer = Name(ent);
            Send(user, _mobState.IsDead(target)
                ? Loc.GetString("vg-analyzer-dead-jim", ("analyzer", analyzer))
                : Loc.GetString("vg-analyzer-glows", ("analyzer", analyzer), ("colour", _random.Pick(GlowColours))));
            return;
        }

        var now = _timing.CurTime;
        var silent = ent.Comp.LastScan + TimeSpan.FromSeconds(1) >= now;
        if (!silent)
            ent.Comp.LastScan = now;

        ent.Comp.LastReading = Analyze(ent, user, target, ent.Comp.Mode, silent) ?? ent.Comp.LastReading;
    }

    protected override void ScanItem(Entity<VgHealthAnalyzerComponent> ent, EntityUid user, EntityUid item)
    {
        // vg13 names the analyzer itself here, not the item.
        var found = _disease.Contamination(item);
        if (found.Count == 0)
        {
            Send(user, Loc.GetString("vg-analyzer-no-pathogen-item", ("analyzer", Name(ent))));
            return;
        }

        Beep(ent, user);
        foreach (var (key, disease) in found)
        {
            Send(user, _disease.VirusDb.TryGetValue(key, out var record)
                ? Loc.GetString("vg-analyzer-pathogen-item-known", ("analyzer", Name(ent)), ("antigen", disease.AntigenString()),
                    ("name", record.Nickname == string.Empty ? record.Name : $"{record.Name} {record.Nickname}"))
                : Loc.GetString("vg-analyzer-pathogen-item-unknown", ("analyzer", Name(ent)), ("form", Content.Server._VG.Disease.VgDisease.FormName(disease.Form))));
        }
    }

    protected override void ShowLastReading(Entity<VgHealthAnalyzerComponent> ent, EntityUid user)
    {
        if (ent.Comp.LastReading is not { } reading)
            return;

        Send(user, Loc.GetString("vg-analyzer-prior"));
        Send(user, reading);
    }

    protected override void SwitchMode(Entity<VgHealthAnalyzerComponent> ent, EntityUid user)
    {
        ent.Comp.Mode = !ent.Comp.Mode;
        _chatLines.ToOne(user, VgHtml.Escape(Loc.GetString(ent.Comp.Mode ? "vg-analyzer-mode-on" : "vg-analyzer-mode-off")),
            ChatChannel.Visual, ent);
    }

    /// <summary>
    ///     vg13 healthanalyze(). Returns the readout (vg13 HTML), or null when nothing was read.
    /// </summary>
    public string? Analyze(EntityUid? analyzer, EntityUid user, EntityUid target, bool mode, bool silent, bool skipChecks = false)
    {
        var body = CompOrNull<VgBodyComponent>(target);

        if (!skipChecks && (_statusEffects.HasEffectComp<ClumsyGrabStatusEffectComponent>(user) || (CompOrNull<VgBodyComponent>(user)?.BrainLoss ?? 0) >= 60) &&
            _random.Prob(0.5f))
        {
            _vgPopup.Visible(user, Markup(Loc.GetString("vg-analyzer-floor-others", ("user", Who(user)))),
                Markup(Loc.GetString("vg-analyzer-floor-self")), null);
            Beep(analyzer ?? user, user);
            Send(user, Loc.GetString("vg-analyzer-floor", ("temperatureClass", TemperatureWarning(target) ? "warning" : "notice")));
            return null;
        }

        if (!HasComp<MobStateComponent>(target))
            return null;

        if (!silent)
        {
            _vgPopup.Visible(user, Markup(Loc.GetString("vg-analyzer-others", ("user", Who(user)), ("target", Who(target)))), null, null);
            Beep(analyzer ?? user, user);
        }

        var damage = _damageable.GetAllDamage(target).DamageDict;
        var oxygen = damage.GetValueOrDefault("Oxygen").Float();
        var toxin = damage.GetValueOrDefault("Toxin").Float();
        var burn = damage.GetValueOrDefault("Burn").Float();
        var brute = damage.GetValueOrDefault("Brute").Float();
        var clone = damage.GetValueOrDefault("Clone").Float();
        var dead = _mobState.IsDead(target);

        var message = new StringBuilder();
        string status;
        if (dead)
        {
            status = Loc.GetString("vg-analyzer-status-dead");
        }
        else
        {
            var maxHealth = body != null ? MaxHealth : AnimalMaxHealth(target);
            var halloss = CompOrNull<VgStatusComponent>(target)?.Halloss ?? 0;
            // vg13 health already has halloss taken off, and the analyzer takes it off again.
            var health = maxHealth - oxygen - toxin - burn - brute - clone - halloss;
            status = Loc.GetString("vg-analyzer-status-healthy", ("percent", Num((health - halloss) / maxHealth * 100)));
        }

        message.Append(Loc.GetString("vg-analyzer-results", ("target", Who(target)), ("status", status)));

        // vg13: a simple animal gets nothing else.
        if (body == null && !HasComp<VgSpeciesComponent>(target))
        {
            Send(user, message.ToString());
            return message.ToString();
        }

        message.Append(Loc.GetString("vg-analyzer-key"));
        message.Append(Loc.GetString("vg-analyzer-specifics",
            ("oxygen", Bold(oxygen)), ("toxin", Bold(toxin)), ("burn", Bold(burn)), ("brute", Bold(brute))));

        var kelvin = CompOrNull<TemperatureComponent>(target)?.Temperature ?? 310.055f;
        message.Append(Loc.GetString("vg-analyzer-temperature",
            ("class", TemperatureWarning(target) ? "warning" : "notice"),
            ("celsius", Num(MathF.Round((kelvin - T0C) * 10) / 10)),
            ("fahrenheit", Num(MathF.Round((kelvin * 1.8f - 459.67f) * 10) / 10))));

        if (dead && body?.TimeOfDeath is { } tod)
            message.Append(Loc.GetString("vg-analyzer-time-of-death", ("time", tod)));

        if (body != null && mode)
        {
            message.Append(Loc.GetString("vg-analyzer-localized"));
            var any = false;
            foreach (var limb in body.Limbs.Values)
            {
                if (limb.BruteDamage <= 0 && limb.BurnDamage <= 0)
                    continue;

                any = true;
                message.Append(Loc.GetString("vg-analyzer-limb", ("limb", Capitalize(Loc.GetString(limb.Name))),
                    ("brute", Num(limb.BruteDamage)), ("burn", Num(limb.BurnDamage))));
                if ((limb.Status & VgLimbStatus.Bleeding) != 0)
                    message.Append(Loc.GetString("vg-analyzer-limb-bleeding"));
                // vg13 checks (status & is_peg()), the status's lowest bit (cut away), not whether it's a peg.
                if (limb.IsPeg && (limb.Status & VgLimbStatus.CutAway) != 0)
                    message.Append(Loc.GetString("vg-analyzer-limb-wood"));
                if (limb.IsRobotic && (limb.Status & VgLimbStatus.CutAway) != 0)
                    message.Append(Loc.GetString("vg-analyzer-limb-metal"));
            }

            if (!any)
                message.Append(Loc.GetString("vg-analyzer-no-limb-damage"));
        }

        // vg13: strains the virus database knows are named, with their antigens.
        var pathogens = _disease.Diseases(target);
        if (pathogens.Count == 0)
            message.Append(Loc.GetString("vg-analyzer-no-pathogen"));
        foreach (var (key, disease) in pathogens)
        {
            message.Append(_disease.VirusDb.TryGetValue(key, out var record)
                ? Loc.GetString("vg-analyzer-pathogen-known", ("strength", disease.Strength), ("antigen", disease.AntigenString()),
                    ("name", record.Nickname == string.Empty ? record.Name : $"{record.Name} \"{record.Nickname}\""))
                : Loc.GetString("vg-analyzer-pathogen-unknown", ("strength", disease.Strength), ("form", Content.Server._VG.Disease.VgDisease.FormName(disease.Form))));
        }

        if (clone > 0)
            message.Append(Loc.GetString("vg-analyzer-clone"));

        var brainLoss = body?.BrainLoss ?? 0;
        var hasBrain = body == null || body.Organs.ContainsKey(VgOrgans.Brain);
        if (brainLoss >= 100 || !hasBrain)
            message.Append(Loc.GetString("vg-analyzer-braindead"));
        else if (brainLoss >= 60)
            message.Append(Loc.GetString("vg-analyzer-brain-severe"));
        else if (brainLoss >= 10)
            message.Append(Loc.GetString("vg-analyzer-brain-significant"));

        if (body != null)
        {
            var fracture = false;
            foreach (var limb in body.Limbs.Values)
            {
                if (!fracture && limb.IsBroken)
                {
                    message.Append(Loc.GetString("vg-analyzer-fractures"));
                    fracture = true;
                }

                if (limb.Wounds.Exists(_body.IsInternal))
                    message.Append(Loc.GetString("vg-analyzer-internal-bleeding"));
            }

            if (TryComp<BloodstreamComponent>(target, out var bloodstream) && body.HasBlood)
            {
                var volume = MathF.Round(_bloodstream.GetBloodLevel((target, bloodstream)) * BloodVolumeMax);
                var percent = MathF.Round(volume / BloodVolumeMax * 100);
                var key = volume switch
                {
                    >= BloodVolumeSafe => "vg-analyzer-blood-normal",
                    >= BloodVolumeOkay => "vg-analyzer-blood-low",
                    >= BloodVolumeBad => "vg-analyzer-blood-serious",
                    >= BloodVolumeSurvive => "vg-analyzer-blood-critical",
                    _ => "vg-analyzer-blood-fatal",
                };
                message.Append(Loc.GetString(key, ("percent", Num(percent)), ("volume", Num(volume))));
            }

            var weak = body.Pulse is VgPulse.Thready or VgPulse.None;
            message.Append(Loc.GetString("vg-analyzer-pulse", ("colour", weak ? "red" : "blue"),
                ("pulse", VgHtml.Escape(_body.GetPulse(body, true)))));

            if (dead)
            {
                message.Append(Loc.GetString(CanRevive(target) switch
                {
                    VgRevive.InBody => "vg-analyzer-revive-body",
                    VgRevive.Ghosting => "vg-analyzer-revive-ghost",
                    _ => "vg-analyzer-revive-no",
                }));
            }
        }

        var text = message.ToString();
        Send(user, text);
        return text;
    }

    /// <summary>
    ///     vg13 check_can_revive(): no mind, no revival; a player in the body can be brought back, and so can one whose
    ///     ghost could still go back into it.
    /// </summary>
    public VgRevive CanRevive(EntityUid target)
    {
        if (!_mobState.IsDead(target) || !_minds.TryGetMind(target, out _, out var mind))
            return VgRevive.No;

        if (HasComp<ActorComponent>(target))
            return VgRevive.InBody;

        if (mind.VisitingEntity is { } ghost && TryComp<GhostComponent>(ghost, out var ghostComp) && ghostComp.CanReturnToBody &&
            HasComp<ActorComponent>(ghost))
        {
            return VgRevive.Ghosting;
        }

        return VgRevive.No;
    }

    /// <summary>
    ///     vg13 undergoing_hypothermia() or undergoing_hyperthermia(): the temperature line turns into a warning.
    /// </summary>
    private bool TemperatureWarning(EntityUid target)
    {
        if (CompOrNull<VgBodyTemperatureComponent>(target)?.Hypothermia is { } stage && stage != VgHypothermia.None)
            return true;

        var heatLevel = _species.Get(target)?.HeatLevel1 ?? 360;
        return CompOrNull<TemperatureComponent>(target)?.Temperature > heatLevel;
    }

    private float AnimalMaxHealth(EntityUid target)
    {
        return _thresholds.TryGetDeadThreshold(target, out var threshold) ? threshold.Value.Float() : MaxHealth;
    }

    private void Beep(EntityUid source, EntityUid user)
    {
        _audio.PlayPvs(CompOrNull<VgHealthAnalyzerComponent>(source)?.Sound ?? new VgHealthAnalyzerComponent().Sound, user);
    }

    private void Send(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }

    private static string Markup(string html)
    {
        return VgHtml.ToMarkup(html);
    }

    private string Who(EntityUid uid)
    {
        return VgHtml.Escape(Identity.Name(uid, EntityManager));
    }

    private string Name(EntityUid uid)
    {
        return VgHtml.Escape(base.Name(uid));
    }

    /// <summary>
    ///     vg13 <c>damage &gt; 50 ? "&lt;b&gt;[damage]&lt;/b&gt;" : damage</c>.
    /// </summary>
    private static string Bold(float amount)
    {
        return amount > 50 ? $"<b>{Num(amount)}</b>" : Num(amount);
    }

    /// <summary>
    ///     A number as DM prints it: up to six significant digits, no trailing zeros.
    /// </summary>
    public static string Num(float value)
    {
        return value.ToString("G6", CultureInfo.InvariantCulture);
    }

    private static string Capitalize(string text)
    {
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}

/// <summary>
///     vg13 CAN_REVIVE_NO, CAN_REVIVE_GHOSTING and CAN_REVIVE_IN_BODY.
/// </summary>
public enum VgRevive : byte
{
    No,
    Ghosting,
    InBody,
}
