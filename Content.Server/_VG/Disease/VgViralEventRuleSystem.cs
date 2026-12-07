// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.StationEvents.Components;
using Content.Server.StationEvents.Events;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Station.Components;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 viral_infection.dm and viral_outbreak.dm: start() makes the strain and infects the crew at once;
///     announce() comes later (biohazard_alert(level)), and the rule ends with it.
/// </summary>
public sealed partial class VgViralEventRuleSystem : StationEventSystem<VgViralEventRuleComponent>
{
    [Dependency] private VgDiseaseSystem _disease = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<DepartmentPrototype> Medical = "Medical";

    protected override void Started(Entity<VgViralEventRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);
        var comp = ent.Comp1;

        if (Station.TryGetRandomStation<StationEventEligibleComponent>(out var station))
            comp.Station = station.Value.Owner;

        var disease = _disease.RandomWeightedDisease(comp.Source);
        disease.Origin = comp.Origin;
        _disease.MakeRandom(disease, (comp.Strength.X, comp.Strength.Y), (comp.Robustness.X, comp.Robustness.Y), comp.Antigens, comp.Badness);

        // vg13: level = clamp(round((get_total_badness() + 1) / 2), 1, 8).
        comp.Level = Math.Clamp((disease.TotalBadness() + 1) / 2, 1, 8);
        comp.AnnounceTime = Timing.CurTime + TimeSpan.FromSeconds(RobustRandom.NextDouble(0, comp.MaxAnnounceDelay.TotalSeconds));

        var infected = SpreadAmongCrew(disease, comp.Origin);
        AdminLogManager.Add(Shared.Database.LogType.EventStarted, Shared.Database.LogImpact.High,
            $"vg13 {comp.Origin}: {disease.Name()} ({disease.Key}), level {comp.Level}, infected {infected} of the crew");
    }

    protected override void ActiveTick(EntityUid uid, VgViralEventRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, comp, gameRule, frameTime);
        if (Timing.CurTime < comp.AnnounceTime)
            return;

        BiohazardAlert(comp.Station, comp.Level);
        GameTicker.EndGameRule((uid, gameRule));
    }

    /// <summary>
    ///     vg13 spread_disease_among_crew(): one in ten (and one more) of the living players on the station that the
    ///     strain can infect get it.
    /// </summary>
    public int SpreadAmongCrew(VgDisease disease, string reason)
    {
        var candidates = new List<EntityUid>();
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } mob || !TryComp<VgDiseaseCarrierComponent>(mob, out var carrier))
                continue;
            if (_mobState.IsDead(mob) || Station.GetOwningStation(mob) == null || !_disease.CanInfect((mob, carrier), disease))
                continue;
            candidates.Add(mob);
        }

        var count = Math.Min(candidates.Count, 1 + candidates.Count / 10);
        var infected = 0;
        for (var i = 0; i < count; i++)
        {
            var mob = RobustRandom.PickAndTake(candidates);
            if (_disease.Infect(mob, disease, true, reason))
                infected++;
        }
        return infected;
    }

    /// <summary>vg13 biohazard_alert(level): the announcement, read out with the level.</summary>
    public void BiohazardAlert(EntityUid? station, int level)
    {
        level = Math.Clamp(level, 1, 8);
        var sender = Loc.GetString("vg-biohazard-alert-title");
        var sound = new SoundPathSpecifier($"/Audio/_VG/Announcements/outbreak{level}.ogg");
        if (station is { } uid && Exists(uid))
        {
            var message = Loc.GetString("vg-biohazard-alert", ("level", level), ("station", Name(uid)));
            ChatSystem.DispatchStationAnnouncement(uid, message, sender, announcementSound: sound);
        }
        else
        {
            var message = Loc.GetString("vg-biohazard-alert", ("level", level), ("station", Loc.GetString("vg-biohazard-alert-the-station")));
            ChatSystem.DispatchGlobalAnnouncement(message, sender, announcementSound: sound);
        }
    }

    /// <summary>
    ///     vg13 number_active_with_role()["Medical"]: players in a medical job. The event scheduler asks before
    ///     picking a viral event.
    /// </summary>
    public int ActiveMedical()
    {
        if (!_proto.TryIndex(Medical, out var department))
            return 0;

        var count = 0;
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } mob || !_mind.TryGetMind(mob, out var mind, out _))
                continue;
            if (_jobs.MindTryGetJobId(mind, out var job) && job is { } id && department.Roles.Contains(id))
                count++;
        }
        return count;
    }

    /// <summary>vg13 can_start().</summary>
    public bool CanStart(EntityPrototype prototype)
    {
        return !prototype.TryGetComponent<VgViralEventRuleComponent>(out var comp, EntityManager.ComponentFactory)
               || ActiveMedical() >= comp.MinMedical;
    }
}
