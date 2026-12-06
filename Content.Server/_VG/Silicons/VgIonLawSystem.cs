// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server.Shuttles.Components;
using Content.Server.Silicons.Laws;
using Content.Shared.Dataset;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Silicons;

/// <summary>
/// vg13's ion laws: generate_ion_law() (code/modules/events/ion_storm.dm) and add_ion_law() (datums/ai_laws.dm).
/// </summary>
public sealed partial class VgIonLawSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SiliconLawSystem _law = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;

    public const int FragmentCount = 28;
    public const int BodyCount = 6;

    /// <summary>vg13 generate_ion_law(syndicate): a whole ion law. The LOIC (syndicate) narrows the terms to harmful ones 80% of the time.</summary>
    public string Generate(bool syndicate = false)
    {
        var hostile = syndicate && _random.Prob(0.8f);
        var bio = hostile ? "VgIonSyndicateBio" : "VgIonBio";
        var bioAct = hostile ? "VgIonSyndicateBioAct" : "VgIonBioAct";
        var mach = hostile ? "VgIonSyndicateMach" : "VgIonMach";
        var machAct = hostile ? "VgIonSyndicateMachAct" : "VgIonMachAct";

        var players = CrewNames();
        if (players.Count == 0)
            players.Add(Loc.GetString("vg-ion-default-player"));

        // vg13 builds its fragment list once, each with its own picks, then picks fragments from it (repeats included).
        var fragments = new string[FragmentCount];
        for (var i = 0; i < FragmentCount; i++)
        {
            fragments[i] = Loc.GetString($"vg-ion-fragment-{i + 1}",
                ("bio", Pick(bio)),
                ("bioDesc", Pick("VgIonBioDesc")),
                ("bioDesc2", Pick("VgIonBioDesc")),
                ("bioAct", Pick(bioAct)),
                ("player", _random.Pick(players)),
                ("mach", Pick(mach)),
                ("machDesc", Pick("VgIonMachDesc")),
                ("machDesc2", Pick("VgIonMachDesc")),
                ("machAct", Pick(machAct)),
                ("area", Pick("VgIonArea")),
                ("areaDesc", Pick("VgIonAreaDesc")),
                ("obj", Pick("VgIonObj")),
                ("objDesc", Pick("VgIonObjDesc")),
                ("objDesc2", Pick("VgIonObjDesc")),
                ("objAct", Pick("VgIonObjAct")),
                ("objWear", Pick("VgIonObjWear")));
        }

        var body = Loc.GetString($"vg-ion-body-{_random.Next(BodyCount) + 1}",
            ("a", _random.Pick(fragments)),
            ("b", _random.Pick(fragments)),
            ("c", _random.Pick(fragments)));

        return Loc.GetString("vg-ion-law",
            ("prefix", Pick("VgIonPrefix")),
            ("body", body),
            ("suffix", Pick("VgIonSuffix"))).Trim();
    }

    private string Pick(ProtoId<DatasetPrototype> dataset)
    {
        return _random.Pick(_proto.Index(dataset).Values);
    }

    /// <summary>vg13: the real names of every human with a player, away from Central Command.</summary>
    private List<string> CrewNames()
    {
        var centcomm = new HashSet<EntityUid>();
        var ccQuery = EntityQueryEnumerator<StationCentcommComponent>();
        while (ccQuery.MoveNext(out var cc))
        {
            if (cc.MapEntity is { } map)
                centcomm.Add(map);
        }

        var names = new List<string>();
        var query = EntityQueryEnumerator<ActorComponent, HumanoidProfileComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.MapUid is { } mapUid && centcomm.Contains(mapUid))
                continue;
            names.Add(Name(uid));
        }

        return names;
    }

    /// <summary>
    /// vg13 add_ion_law(): an ion law goes on top of the silicon's laws, after the ion laws already there,
    /// and nothing else changes. It shows with SS14's scrambled number.
    /// </summary>
    public void AddIonLaw(Entity<SiliconLawBoundComponent?> silicon, string law)
    {
        if (!Resolve(silicon, ref silicon.Comp, false))
            return;

        var laws = _law.GetLaws(silicon, silicon.Comp).Clone();
        var ion = laws.Laws.Where(l => l.Corrupted).ToList();
        // Between a law zero (an emag's, at 0) and the first inherent law (1).
        var order = ion.Count > 0 ? ion.Max(l => l.Order) + FixedPoint2.New(0.01) : FixedPoint2.New(0.5);

        laws.Laws.Add(new SiliconLaw
        {
            LawString = law,
            Order = order,
            LawIdentifierOverride = Loc.GetString("ion-storm-law-scrambled-number",
                ("length", _random.Next(SharedSiliconLawSystem.IonStormIdentifierMinLength,
                    SharedSiliconLawSystem.IonStormIdentifierMaxLength))),
            Corrupted = true,
        });
        SiliconLawSystem.RankLaws(laws.Laws);

        EnsureComp<SiliconLawProviderComponent>(silicon);
        var ev = new IonStormLawsEvent(laws);
        RaiseLocalEvent(silicon, ref ev);
    }

    /// <summary>
    /// vg13 generate_ion_law() hands the law to every AI that isn't a traitor; borgs get it through their AI's law sync.
    /// Until vg13's law sync is ported, station borgs get it directly. Derelict borgs (spawned ion stormed) are unlinked,
    /// so they don't; emagged ones ignore it (SS14's <c>OnIonStormLaws</c>).
    /// </summary>
    public List<EntityUid> IonStormTargets(EntityUid? station)
    {
        var targets = new List<EntityUid>();
        var query = EntityQueryEnumerator<SiliconLawBoundComponent, SiliconLawProviderComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (IsAi(uid))
            {
                if (_mind.TryGetMind(uid, out var mindId, out _) && _roles.MindIsAntagonist(mindId))
                    continue;
                targets.Add(uid);
                continue;
            }

            if (!HasComp<BorgChassisComponent>(uid) || HasComp<StartIonStormedComponent>(uid))
                continue;
            if (station != null && CompOrNull<StationMemberComponent>(xform.GridUid)?.Station != station)
                continue;
            targets.Add(uid);
        }

        return targets;
    }

    public bool IsAi(EntityUid uid)
    {
        return HasComp<StationAiHeldComponent>(uid)
            || _stationAi.TryGetCore(uid, out var core) && core.Comp != null;
    }

    /// <summary>Generates one law and gives it to everything <see cref="IonStormTargets"/> finds. Returns the law.</summary>
    public string IonStorm(EntityUid? station, bool syndicate = false)
    {
        var law = Generate(syndicate);
        foreach (var target in IonStormTargets(station))
        {
            AddIonLaw(target, law);
        }

        return law;
    }
}
