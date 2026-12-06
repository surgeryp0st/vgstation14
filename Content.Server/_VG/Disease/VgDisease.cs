using System.Linq;
using Content.Shared._VG.Disease;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 /datum/disease2/disease: one strain of a pathogen, as carried by one host (each host, item or dish holds its
///     own copy, so its stage and ticks are its own). Strains are told apart by <see cref="Key"/>, vg13's
///     "uniqueID-subID".
/// </summary>
public sealed class VgDisease
{
    public VgPathogenForm Form = VgPathogenForm.Virus;

    /// <summary>
    ///     vg13 spread: how it travels. With none it can never leave its host, and so can't be drawn out or cured.
    /// </summary>
    public VgSpread Spread;

    /// <summary>
    ///     0000-9999, rolled when the pathogen is made.
    /// </summary>
    public int UniqueId;

    /// <summary>
    ///     0000-9999, rerolled when an effect or antigen mutates.
    /// </summary>
    public int SubId;

    /// <summary>
    ///     01-99, counted up as mutations of one pathogen get added to the database.
    /// </summary>
    public int ChildId;

    public List<VgDiseaseEffect> Effects = new();

    /// <summary>
    ///     Percent chance a chance to spread takes; drops by 10 (to no less than 10) with every host it jumps to.
    /// </summary>
    public float InfectionChance = 70;

    public float InfectionChanceBase = 70;

    /// <summary>
    ///     Scales how likely it is to mutate; 0 forbids it.
    /// </summary>
    public float MutationModifier = 1;

    /// <summary>
    ///     Goes up by <see cref="Speed"/> each activation (by 10 more with virus food in the body); 100 per stage are
    ///     needed before it can move on.
    /// </summary>
    public int Ticks;

    public int Speed = 1;

    public int Stage = 1;
    public int MaxStage = 4;

    /// <summary>
    ///     Percent chance to move to the next stage once there are enough ticks.
    /// </summary>
    public float StageProb = 10;

    /// <summary>
    ///     Added to the stage when it reaches a new host.
    /// </summary>
    public int StageVariance = -1;

    public VgSpread AllowedTransmission = VgSpread.Blood | VgSpread.Contact | VgSpread.Airborne;

    /// <summary>
    ///     The antibody concentration at which it leaves the body for good.
    /// </summary>
    public float Strength = 100;

    /// <summary>
    ///     The percentage of <see cref="Strength"/> at which antibodies start shutting effects down.
    /// </summary>
    public float Robustness = 100;

    /// <summary>
    ///     A host hotter than this (Kelvin) burns it out.
    /// </summary>
    public float MaxBodyTemperature = 1000;

    /// <summary>
    ///     A host colder than this halts it.
    /// </summary>
    public float MinBodyTemperature = 120;

    public List<string> Antigens = new();

    /// <summary>
    ///     Forms this one wipes out when it's stronger and they share a host.
    /// </summary>
    public List<VgPathogenForm> CanKill = new();

    public string Origin = "Unknown";

    /// <summary>
    ///     vg13 category: which predefined disease this is, if any.
    /// </summary>
    public string Category = string.Empty;

    // Cosmetic, for the growth dish.
    public Color Color = Color.White;
    public int Pattern = 1;
    public Color PatternColor = Color.White;

    /// <summary>
    ///     How far through the fever messages this host is.
    /// </summary>
    public int FeverWarning;

    /// <summary>
    ///     vg13 log: what happened to this strain, for admins.
    /// </summary>
    public List<string> Log = new();

    public string Key => $"{UniqueId}-{SubId}";

    /// <summary>
    ///     vg13 getcopy().
    /// </summary>
    public VgDisease Copy()
    {
        var copy = (VgDisease) MemberwiseClone();
        copy.Antigens = new List<string>(Antigens);
        copy.CanKill = new List<VgPathogenForm>(CanKill);
        copy.Log = new List<string>(Log);
        copy.Effects = Effects.Select(e => e.Copy()).ToList();
        copy.FeverWarning = 0;
        return copy;
    }

    /// <summary>
    ///     vg13 name(): "Virus #0042-01".
    /// </summary>
    public string Name()
    {
        var name = $"{FormName(Form)} #{UniqueId:D4}";
        if (ChildId > 0)
            name += $"-{ChildId:D2}";
        return name;
    }

    /// <summary>
    ///     vg13 real_name(): the form with both IDs.
    /// </summary>
    public string RealName()
    {
        return $"{FormName(Form)} #{UniqueId:D4}-{SubId:D4}";
    }

    public string AntigenString()
    {
        return string.Concat(Antigens);
    }

    /// <summary>
    ///     vg13 get_spread_string().
    /// </summary>
    public string SpreadString()
    {
        var parts = new List<string>();
        if ((Spread & VgSpread.Blood) != 0)
            parts.Add("Blood");
        if ((Spread & VgSpread.Contact) != 0)
            parts.Add("Contact");
        if ((Spread & VgSpread.Airborne) != 0)
            parts.Add("Airborne");
        if ((Spread & VgSpread.Colony) != 0)
            parts.Add("Colonizing");
        if ((Spread & VgSpread.Memetic) != 0)
            parts.Add("Memetic");
        return string.Join(", ", parts);
    }

    /// <summary>
    ///     vg13 get_subdivisions_string(): the antibody concentration that shuts down each stage's effects.
    /// </summary>
    public string SubdivisionsString()
    {
        var subdivision = (Strength - Robustness * Strength / 100) / MaxStage;
        var values = new List<string>();
        for (var i = 1; i <= MaxStage; i++)
        {
            values.Add(MathF.Round(Strength - i * subdivision).ToString());
        }

        return $"({string.Join(", ", values)})";
    }

    public int TotalBadness()
    {
        return Effects.Sum(e => (int) e.Badness);
    }

    public static string FormName(VgPathogenForm form)
    {
        return form switch
        {
            VgPathogenForm.AnomalousMeme => "Anomalous Meme",
            _ => form.ToString(),
        };
    }

    /// <summary>
    ///     vg13 form subtypes' numbers: a fresh strain of that form.
    /// </summary>
    public static VgDisease OfForm(VgPathogenForm form)
    {
        var d = new VgDisease { Form = form };
        switch (form)
        {
            case VgPathogenForm.Virus:
                d.CanKill.Add(VgPathogenForm.Bacteria);
                break;
            case VgPathogenForm.Bacteria:
                // Faster spread and progression, but only 3 stages, and back to stage 1 on every spread.
                d.MaxStage = 3;
                d.InfectionChance = d.InfectionChanceBase = 90;
                d.StageProb = 30;
                d.StageVariance = -4;
                d.CanKill.Add(VgPathogenForm.Parasite);
                break;
            case VgPathogenForm.Parasite:
                // Slower spread; the stage is kept on spread.
                d.InfectionChance = d.InfectionChanceBase = 50;
                d.StageVariance = 0;
                d.CanKill.Add(VgPathogenForm.Virus);
                break;
            case VgPathogenForm.Prion:
                // Very fast progression, very slow spread, and back to stage 1.
                d.InfectionChance = d.InfectionChanceBase = 10;
                d.StageProb = 80;
                d.StageVariance = -10;
                break;
            case VgPathogenForm.Fungus:
                // The most infectious, with a bigger stage setback; can colonize suits.
                d.InfectionChance = d.InfectionChanceBase = 100;
                d.StageProb = 15;
                d.StageVariance = -2;
                d.AllowedTransmission |= VgSpread.Colony;
                break;
            case VgPathogenForm.Meme:
                d.MaxStage = 2;
                d.StageProb = 30;
                d.AllowedTransmission = VgSpread.Blood | VgSpread.Memetic;
                break;
            case VgPathogenForm.AnomalousMeme:
                d.StageProb = 30;
                d.Speed = 2;
                d.Origin = "X Laboratory";
                d.AllowedTransmission = VgSpread.Blood | VgSpread.Memetic;
                break;
        }

        return d;
    }

    /// <summary>
    ///     vg13 type_weight: how often each form turns up in a dish, a maintenance mouse, an infection event and an
    ///     outbreak.
    /// </summary>
    public static int Weight(VgPathogenForm form, VgDiseaseSource source)
    {
        int[] weights = form switch
        {
            VgPathogenForm.Virus => new[] { 2, 1, 1, 1 },
            VgPathogenForm.Bacteria => new[] { 2, 3, 1, 0 },
            VgPathogenForm.Parasite => new[] { 2, 1, 1, 1 },
            VgPathogenForm.Prion => new[] { 2, 0, 0, 1 },
            VgPathogenForm.Fungus => new[] { 1, 0, 0, 0 },
            _ => new[] { 0, 0, 0, 0 },
        };
        return weights[(int) source];
    }
}

/// <summary>
///     vg13 WDISH, WMOUSE, WINFECTION and WOUTBREAK.
/// </summary>
public enum VgDiseaseSource
{
    Dish,
    Mouse,
    Infection,
    Outbreak,
}
