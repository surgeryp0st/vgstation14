using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Disease;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 virusDB's record of an analysed strain.
/// </summary>
public sealed class VgVirusRecord
{
    public int Id;
    public int Sub;
    public int Child;
    public VgPathogenForm Form;
    public string Name = string.Empty;
    public string Nickname = string.Empty;
    public string Description = string.Empty;
    public string Antigen = string.Empty;
    public string SpreadType = string.Empty;
    public string Danger = "Undetermined";
}

/// <summary>
///     Pathogens in blood samples (vg13 blood data["virus2"] and data["immunity"]), vaccines, and the virus database.
/// </summary>
public sealed partial class VgDiseaseSystem
{
    public const string Vaccine = "vaccine";

    /// <summary>
    ///     vg13 ALL_LIMBS, what a splash hits.
    /// </summary>
    private static readonly VgBodyParts[] SplashedLimbs =
    {
        VgBodyParts.Head, VgBodyParts.UpperTorso, VgBodyParts.LowerTorso, VgBodyParts.ArmLeft, VgBodyParts.ArmRight,
        VgBodyParts.HandLeft, VgBodyParts.HandRight, VgBodyParts.LegLeft, VgBodyParts.LegRight, VgBodyParts.FootLeft,
        VgBodyParts.FootRight,
    };

    /// <summary>
    ///     Every strain that went into a blood sample, a dish's blood or a centrifuge, by key: the samples only carry the
    ///     keys. A strain's copy here is frozen as it was when it left its host.
    /// </summary>
    private readonly Dictionary<string, VgDisease> _strains = new();

    /// <summary>
    ///     vg13 virusDB.
    /// </summary>
    public readonly Dictionary<string, VgVirusRecord> VirusDb = new();

    private void InitializeBlood()
    {
        SubscribeLocalEvent<VgDiseaseCarrierComponent, VgBloodDrawnEvent>(OnBloodDrawn);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, ReactionEntityEvent>(OnReaction);
    }

    /// <summary>
    ///     Remembers a strain so blood can carry its key.
    /// </summary>
    public string Remember(VgDisease disease)
    {
        _strains[disease.Key] = disease.Copy();
        return disease.Key;
    }

    /// <summary>
    ///     A remembered strain, as a fresh copy.
    /// </summary>
    public VgDisease? Strain(string key)
    {
        return _strains.TryGetValue(key, out var d) ? d.Copy() : null;
    }

    /// <summary>
    ///     The pathogen data a reagent carries, if any.
    /// </summary>
    public static VgPathogenData? PathogenData(ReagentId reagent)
    {
        return reagent.Data?.OfType<VgPathogenData>().FirstOrDefault();
    }

    /// <summary>
    ///     The strains a solution's blood carries, by key.
    /// </summary>
    public Dictionary<string, VgDisease> BloodPathogens(Solution solution)
    {
        var result = new Dictionary<string, VgDisease>();
        foreach (var reagent in solution.Contents)
        {
            if (PathogenData(reagent.Reagent) is not { } data)
                continue;
            foreach (var key in data.Strains)
            {
                if (!result.ContainsKey(key) && Strain(key) is { } d)
                    result[key] = d;
            }
        }

        return result;
    }

    /// <summary>
    ///     Puts pathogen data on every reagent of <paramref name="solution"/> matching <paramref name="isBlood"/>,
    ///     merging the strains with what's already there; the immune data replaces any older.
    /// </summary>
    public void TagBlood(Solution solution, Func<ReagentId, bool> isBlood, IEnumerable<VgDisease> diseases,
        Dictionary<string, float>? antibodies = null, float immuneStrength = 0, bool keepImmunity = true)
    {
        var keys = diseases.Select(Remember).ToList();
        foreach (var reagent in solution.Contents.ToArray())
        {
            if (!isBlood(reagent.Reagent))
                continue;

            var data = reagent.Reagent.Data?.Where(d => d is not VgPathogenData).Select(d => d.Clone()).ToList() ?? new();
            var old = PathogenData(reagent.Reagent);
            var tag = new VgPathogenData
            {
                Strains = (old?.Strains ?? new()).Union(keys).ToList(),
                Antibodies = antibodies != null ? new Dictionary<string, float>(antibodies) : keepImmunity ? old?.Antibodies : null,
                ImmuneStrength = antibodies != null ? immuneStrength : old?.ImmuneStrength ?? 0,
            };
            if (tag.Strains.Count == 0 && tag.Antibodies == null)
                continue;
            data.Add(tag);

            solution.RemoveReagent(reagent);
            solution.AddReagent(new ReagentId(reagent.Reagent.Prototype, data), reagent.Quantity);
        }
    }

    /// <summary>
    ///     vg13 take_blood(): the sample gets the donor's blood-borne pathogens and a snapshot of its immune system.
    /// </summary>
    private void OnBloodDrawn(Entity<VgDiseaseCarrierComponent> ent, ref VgBloodDrawnEvent args)
    {
        EnsureAntibodies(ent);
        var blood = TryComp<BloodstreamComponent>(ent, out var stream)
            ? stream.BloodReferenceSolution.Contents.Select(r => r.Reagent.Prototype.Id).ToHashSet()
            : new HashSet<string> { "Blood" };
        var diseases = ent.Comp.Diseases.Values.Where(d => (d.Spread & VgSpread.Blood) != 0);
        TagBlood(args.Drawn, r => blood.Contains(r.Prototype.Id), diseases, ent.Comp.Antibodies, EffectiveImmuneStrength(ent));
    }

    /// <summary>
    ///     vg13 blood reaction_mob(): drinking or injecting infected blood infects (forced, past the infection chance but
    ///     not the antibodies); a splash infects through bare skin by contact, or by blood where it's bleeding. vg13
    ///     vaccine on_mob_life(): 20 antibodies against its antigens per unit, as it metabolizes one a tick.
    /// </summary>
    private void OnReaction(Entity<VgDiseaseCarrierComponent> ent, ref ReactionEntityEvent args)
    {
        var reagent = args.ReagentQuantity.Reagent;
        if (args.Reagent.ID == Vaccine && args.Method != ReactionMethod.Touch)
        {
            var antigens = reagent.Data?.OfType<VgVaccineData>().SelectMany(v => v.Antigens).Distinct().ToList();
            if (antigens is { Count: > 0 })
            {
                var doses = Math.Max(1, (int) MathF.Ceiling(args.ReagentQuantity.Quantity.Float()));
                for (var i = 0; i < doses; i++)
                {
                    ApplyVaccine(ent, antigens);
                }
            }

            return;
        }

        if (PathogenData(reagent) is not { Strains.Count: > 0 } data)
            return;

        foreach (var key in data.Strains)
        {
            if (Strain(key) is not { } d)
                continue;

            if (args.Method != ReactionMethod.Touch)
            {
                Infect(ent, d, forced: true, notes: "(Drank/Injected with infected blood)");
                continue;
            }

            // Every limb splashed: blocked only if each is covered sterile.
            var block = SplashedLimbs.All(p => ContactSterile(ent, p));
            var bleeding = SplashedLimbs.Any(p => Bleeding(ent, p));
            if ((d.Spread & VgSpread.Colony) != 0 && SuitableColony(ent))
                Infect(ent, d, notes: "(Colonized, splashed with infected blood)");
            else if (!block && (d.Spread & VgSpread.Contact) != 0)
                Infect(ent, d, notes: "(Contact, splashed with infected blood)");
            else if (!block && bleeding && (d.Spread & VgSpread.Blood) != 0)
                Infect(ent, d, notes: "(Blood, splashed with infected blood)");
        }
    }

    /// <summary>
    ///     vg13 addToDB(): files a strain the first time it's analysed, numbering it among its pathogen's mutations.
    ///     Whether it was new.
    /// </summary>
    public bool AddToDb(VgDisease d)
    {
        if (VirusDb.ContainsKey(d.Key))
            return false;

        d.ChildId = VirusDb.Values.Count(r => r.Id == d.UniqueId);
        VirusDb[d.Key] = new VgVirusRecord
        {
            Id = d.UniqueId,
            Sub = d.SubId,
            Child = d.ChildId,
            Form = d.Form,
            Name = d.Name(),
            Description = Info(d),
            Antigen = d.AntigenString(),
            SpreadType = d.SpreadString(),
        };
        return true;
    }

    /// <summary>
    ///     A strain's database name, with its nickname: vg13's "Virus #0042-01 \"nick\"", or "Unknown Virus".
    /// </summary>
    public string DbName(VgDisease d, bool unknownIfMissing = true)
    {
        if (!VirusDb.TryGetValue(d.Key, out var record))
            return unknownIfMissing ? Loc.GetString("vg-virology-unknown", ("form", VgDisease.FormName(d.Form))) : d.Name();

        return record.Nickname == string.Empty ? record.Name : $"{record.Name} \"{record.Nickname}\"";
    }

    /// <summary>
    ///     vg13 get_info(): the analysis sheet.
    /// </summary>
    public string Info(VgDisease d)
    {
        var r = $"GNAv3 {d.Name()}";
        r += $"<BR>Strength / Robustness : <b>{d.Strength}% / {d.Robustness}%</b> - {d.SubdivisionsString()}";
        r += $"<BR>Infectability : <b>{d.InfectionChance}%</b>";
        r += $"<BR>Spread forms : <b>{d.SpreadString()}</b>";
        r += $"<BR>Progress Speed : <b>{d.StageProb}%</b>";
        foreach (var e in d.Effects)
        {
            r += $"<BR> &#x25CF; <b>Stage {e.Stage} - {Loc.GetString($"vg-disease-effect-{e.Id}")}</b> (Danger: {(int) e.Badness}). " +
                 $"Strength: <b>{e.Multiplier}</b>. Occurrence: <b>{e.Chance}%</b>.";
            r += $"<BR>&nbsp;&nbsp;&nbsp;&nbsp;{Loc.GetString($"vg-disease-effect-{e.Id}-desc")}";
        }

        r += $"<BR><BR>Antigen pattern: {d.AntigenString()}";
        r += $"<BR><i>last analyzed at: {_timing.CurTime:hh\\:mm}</i>";
        return r;
    }
}
