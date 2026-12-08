namespace Content.Shared._VG.Genetics;

/// <summary>vg13 M_* mutations that other systems check, by the names the gene prototypes give them.</summary>
public static class VgMutations
{
    public const string NoBreath = "no_breath";
    public const string Regenerate = "regen";
    public const string Run = "run";
    public const string ResistHeat = "resist_heat";
    public const string ResistCold = "resist_cold";
    public const string NoPrints = "fingerprints";
    public const string NoShock = "no_shock";
    public const string Dwarf = "dwarf";
    public const string Clumsy = "clumsy";
    public const string Vegan = "vegan";
    public const string XRay = "xray";
    public const string Sober = "sober";
    public const string PsyResist = "psy_resist";
    public const string Strong = "strong";
    public const string Tk = "tk";
    public const string Horns = "horns";
    public const string Sans = "sans";
    public const string ToxicFarts = "toxic_farts";
    public const string SuperFart = "super_fart";
    public const string Lactose = "lactose";
    public const string Noir = "noir";
    public const string Hulk = "hulk";
    public const string Morph = "morph";
    public const string RemoteView = "remote_view";

    /// <summary>vg13 <c>(M in mutations)</c>.</summary>
    public static bool Has(IEntityManager entMan, EntityUid uid, string mutation)
    {
        return entMan.TryGetComponent<VgDnaComponent>(uid, out var dna) && dna.Mutations.Contains(mutation);
    }
}
