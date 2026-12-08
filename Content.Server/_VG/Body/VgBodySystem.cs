using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Robust.Shared.Random;
using Content.Shared.FixedPoint;
using Content.Shared.Body.Systems;
using Content.Shared.Body.Components;

namespace Content.Server._VG.Body;

/// <summary>
///     The server half of the vg13 limb model: the parts that touch server-only systems (bloodstream, chat emotes).
/// </summary>
public sealed partial class VgBodySystem : SharedVgBodySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem _vgSolutions = default!;
    [Dependency] private IRobustRandom Random = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private Content.Shared._VG.Species.VgSpeciesSystem _species = default!;
    [Dependency] private Content.Server._VG.Cleaning.VgFloorSystem _vgFloor = default!;
    [Dependency] private Content.Server._VG.Disease.VgDiseaseSystem _disease = default!;
    [Dependency] private EntityQuery<Content.Shared.Mobs.Components.MobStateComponent> _mobStateQuery = default!;

    /// <summary>
    ///     vg13 last_emote_sound, per mob.
    /// </summary>
    private readonly Dictionary<EntityUid, TimeSpan> _lastScreamSound = new();

    /// <summary>
    ///     vg13 BLOOD_VOLUME_MAX, used to scale vg13 blood amounts onto the SS14 bloodstream until blood is ported.
    /// </summary>
    private const float VgBloodVolumeMax = 560f;

    public override void Initialize()
    {
        base.Initialize();
        InitializeHead();
        InitializeYank();

        SubscribeLocalEvent<VgBodyComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgBodyComponent, ComponentShutdown>((uid, _, _) => _lastScreamSound.Remove(uid));
        SubscribeLocalEvent<VgBodyComponent, Content.Shared._VG.Radiation.VgNosebleedEvent>(OnNosebleed);
        SubscribeLocalEvent<VgBodyComponent, Content.Shared.Mobs.MobStateChangedEvent>(OnMobStateChanged);
    }

    /// <summary>
    ///     vg13 drip(1): a drop of blood, if there's any to lose.
    /// </summary>
    private void OnNosebleed(Entity<VgBodyComponent> ent, ref Content.Shared._VG.Radiation.VgNosebleedEvent args)
    {
        if (!ent.Comp.HasBlood || !TryComp<BloodstreamComponent>(ent, out var bloodstream) || _bloodstream.GetBloodLevel((ent, bloodstream)) <= 0)
            return;

        Drip(ent, CalcBloodLoss(ent));
        _vgPopup.Self(ent, Loc.GetString("vg-radiation-nosebleed"), null, Content.Shared.Popups.PopupType.MediumCaution);
    }

    private void OnStartup(Entity<VgBodyComponent> ent, ref ComponentStartup args)
    {
        // The client can't see the bloodstream, so tell it whether this mob bleeds.
        ent.Comp.HasBlood = HasComp<BloodstreamComponent>(ent);
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 seconds between scream sounds (last_emote_sound, "prevent scream spam").
    /// </summary>
    private static readonly TimeSpan ScreamSoundCooldown = TimeSpan.FromSeconds(3);

    protected override void Scream(EntityUid uid)
    {
        AudibleScream(uid);
    }

    /// <summary>
    ///     vg13 audible_scream() (a forced "scream" emote, /datum/emote/living/carbon/sound/run_emote()): the dead make
    ///     no sound at all, nor does anything that feels no pain. Otherwise the mob screams even unconscious, but the
    ///     scream sound plays once in 3 seconds at most ("screams in agony!"); a scream in between is only the line
    ///     "screams!". So a shotgun's pellets, landing together, make one scream.
    /// </summary>
    public void AudibleScream(EntityUid uid)
    {
        if (_mobStateQuery.TryComp(uid, out var mobState) && mobState.CurrentState == Content.Shared.Mobs.MobState.Dead)
            return;
        if (!FeelsPain(uid) || _species.Get(uid)?.NoPain == true)
            return;

        var now = Timing.CurTime;
        if (_lastScreamSound.TryGetValue(uid, out var last) && now - last < ScreamSoundCooldown)
        {
            _chat.VgEmoteLine(uid, Loc.GetString("chat-emote-msg-scream"));
            return;
        }

        _lastScreamSound[uid] = now;
        // SS14's scream emote plays the species' scream; the line is vg13's sound_message.
        if (_chat.TryEmoteWithoutChat(uid, "Scream", ignoreActionBlocker: true))
            _chat.VgEmoteLine(uid, Loc.GetString("vg-emote-scream-agony"));
        else
            _chat.VgEmoteLine(uid, Loc.GetString("chat-emote-msg-scream"));
    }

    protected override float BloodLossReagents(EntityUid uid, float factor)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream) ||
            !_vgSolutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            return factor;
        }

        if (chemicals.ContainsReagent("hyperzine", null))
            factor += 0.3f;
        if (chemicals.ContainsReagent("inaprovaline", null))
            factor -= 0.3f;
        if (chemicals.ContainsReagent("bicaridine", null))
            factor -= 0.3f;
        // Clotting agent and biofoam stop bleeding entirely; feverfew, a powerful anticoagulant, overrides them.
        if (chemicals.ContainsReagent("clotting_agent", null) || chemicals.ContainsReagent("biofoam", null))
            factor = 0;
        if (chemicals.ContainsReagent("feverfew", null))
            factor = 1;

        if (TryComp<Content.Shared.Temperature.Components.TemperatureComponent>(uid, out var temperature) &&
            temperature.Temperature < 170)
        {
            factor = 0;
        }

        return factor;
    }

    protected override bool HasClottingAgent(EntityUid uid)
    {
        return TryComp<BloodstreamComponent>(uid, out var bloodstream) &&
               _vgSolutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals) &&
               chemicals.ContainsReagent("clotting_agent", null);
    }

    protected override void Drip(EntityUid uid, float amount)
    {
        if (amount <= 0)
            return;

        RemoveBlood(uid, amount);
        if (_species.Get(uid)?.NoBlood == true)
            return;

        if (_vgFloor.BloodSplatter(Transform(uid).Coordinates, BloodColor(uid), BloodDna(uid), large: false) is { } drop)
            _disease.BloodMess(drop, uid);
    }

    /// <summary>
    ///     vg13 blood_DNA of a mob's blood: its DNA, if it has any.
    /// </summary>
    public string[] BloodDna(EntityUid uid)
    {
        return TryComp<Content.Shared.Forensics.Components.DnaComponent>(uid, out var mobDna) && mobDna.DNA is { } strand
            ? new[] { strand }
            : Array.Empty<string>();
    }

    protected override void RemoveBlood(EntityUid uid, float amount)
    {
        if (amount <= 0 || !TryComp<BloodstreamComponent>(uid, out var bloodstream))
            return;

        FixedPoint2 maxVolume = (bloodstream.BloodReferenceSolution.Volume * bloodstream.MaxVolumeModifier);
        var scale = maxVolume.Float() / VgBloodVolumeMax;
        _bloodstream.TryModifyBloodLevel((uid, bloodstream), FixedPoint2.New(-amount * scale));
    }
}
