using System.Linq;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._VG.Preferences;

/// <summary>
///     vg13's DISABILITY_FLAG_* choices ("Handicaps" in character setup).
/// </summary>
[Flags]
[Serializable, NetSerializable]
public enum VgDisability
{
    None = 0,
    NeedsGlasses = 1 << 0,
    Obese = 1 << 1,
    Seizures = 1 << 2,
    Deaf = 1 << 3,
    Blind = 1 << 4,
    Mute = 1 << 5,
    Vegan = 1 << 6,
    Asthma = 1 << 7,
    LactoseIntolerant = 1 << 8,
    Lisp = 1 << 9,
    Anemia = 1 << 10,
    ElectromagneticHypersensitivity = 1 << 11,
}

/// <summary>
///     What vg13 can do to a limb before the round: organ_data "amputated", "cyborg" or "peg".
/// </summary>
[Serializable, NetSerializable]
public enum VgLimbChoice : byte
{
    Normal,
    Amputated,
    Prosthesis,
    Peg,
}

/// <summary>
///     organ_data "assisted" or "mechanical".
/// </summary>
[Serializable, NetSerializable]
public enum VgOrganChoice : byte
{
    Normal,
    Assisted,
    Mechanical,
}

/// <summary>
///     vg13's backbaglist, in its order.
/// </summary>
[Serializable, NetSerializable]
public enum VgBackpackChoice : byte
{
    Nothing,
    Backpack,
    Satchel,
    SatchelAlt,
    MessengerBag,
}

[Serializable, NetSerializable]
public enum VgNanotrasenRelation : byte
{
    Loyal,
    Supportive,
    Neutral,
    Skeptical,
}

/// <summary>
///     vg13 SECURITY_*: what an ATM asks for before opening the account.
/// </summary>
[Serializable, NetSerializable]
public enum VgBankSecurity : byte
{
    /// <summary>The card is enough.</summary>
    Zero,

    /// <summary>Account number and PIN.</summary>
    One,

    /// <summary>Card, account number and PIN.</summary>
    Two,
}

/// <summary>
///     The character options of vg13's preferences window that SS14's profile doesn't have. Saved with the profile as
///     one JSON column (VgCharacterSettingsJson on the server: the client sandbox has no System.Text.Json).
/// </summary>
[DataDefinition]
[Serializable, NetSerializable]
public sealed partial class VgCharacterSettings : IEquatable<VgCharacterSettings>
{
    public const int MaxRecordLength = 3000;
    public const int MaxJobTitles = 64;
    public const int MaxJobTitleLength = 48;

    /// <summary>vg13 has 19 entries in underwear_m and underwear_f, "None" included.</summary>
    public const int UnderwearCount = 19;

    /// <summary>vg13 configurable_limbs: the port's limb ids, each hand and foot hanging off its arm or leg.</summary>
    public static readonly (string Limb, string? Parent, string? Child)[] Limbs =
    {
        ("l_arm", null, "l_hand"),
        ("l_hand", "l_arm", null),
        ("r_arm", null, "r_hand"),
        ("r_hand", "r_arm", null),
        ("l_leg", null, "l_foot"),
        ("l_foot", "l_leg", null),
        ("r_leg", null, "r_foot"),
        ("r_foot", "r_leg", null),
    };

    public static readonly string[] Organs = { "heart", "eyes", "lungs", "liver", "kidneys" };

    [DataField] public VgDisability Disabilities { get; set; }
    [DataField] public Dictionary<string, VgLimbChoice> LimbChoices { get; set; } = new();
    [DataField] public Dictionary<string, VgOrganChoice> OrganChoices { get; set; } = new();

    /// <summary>Index into vg13's underwear list; 0 is "None".</summary>
    [DataField] public int Underwear { get; set; }

    [DataField] public VgBackpackChoice Backpack { get; set; } = VgBackpackChoice.Backpack;
    [DataField] public VgNanotrasenRelation Relation { get; set; } = VgNanotrasenRelation.Neutral;
    [DataField] public string MedicalRecord { get; set; } = string.Empty;
    [DataField] public string SecurityRecord { get; set; } = string.Empty;
    [DataField] public string EmploymentRecord { get; set; } = string.Empty;
    [DataField] public VgBankSecurity BankSecurity { get; set; } = VgBankSecurity.Zero;

    /// <summary>Percent of wages paid into the ID's virtual wallet.</summary>
    [DataField] public int WageRatio { get; set; } = 50;

    /// <summary>vg13 player_alt_titles: the alternative title picked for a job (job id to a vgJob title key).</summary>
    [DataField] public Dictionary<string, string> JobTitles { get; set; } = new();

    [DataField] public bool AlwaysRandomName { get; set; }
    [DataField] public bool AlwaysRandomBody { get; set; }

    public VgLimbChoice GetLimb(string limb)
    {
        return LimbChoices.GetValueOrDefault(limb);
    }

    public VgOrganChoice GetOrgan(string organ)
    {
        return OrganChoices.GetValueOrDefault(organ);
    }

    /// <summary>
    ///     vg13's limbs menu: amputating or replacing an arm or leg takes its hand or foot with it, and making a hand
    ///     or foot normal again makes the arm or leg normal too.
    /// </summary>
    public void SetLimb(string limb, VgLimbChoice choice)
    {
        var entry = Limbs.FirstOrDefault(l => l.Limb == limb);
        if (entry.Limb == null)
            return;

        Set(limb, choice);
        var other = choice == VgLimbChoice.Normal ? entry.Parent : entry.Child;
        if (other != null)
            Set(other, choice);

        void Set(string id, VgLimbChoice value)
        {
            if (value == VgLimbChoice.Normal)
                LimbChoices.Remove(id);
            else
                LimbChoices[id] = value;
        }
    }

    public void SetOrgan(string organ, VgOrganChoice choice)
    {
        if (!Organs.Contains(organ))
            return;

        if (choice == VgOrganChoice.Normal)
            OrganChoices.Remove(organ);
        else
            OrganChoices[organ] = choice;
    }

    /// <summary>
    ///     Drops anything a client could send that character setup can't produce.
    /// </summary>
    public void EnsureValid(string species)
    {
        var all = Enum.GetValues<VgDisability>().Aggregate(VgDisability.None, (a, b) => a | b);
        Disabilities &= all;

        // vg13 only offers obesity to humans.
        if (species != "Human")
            Disabilities &= ~VgDisability.Obese;

        LimbChoices = LimbChoices
            .Where(p => Limbs.Any(l => l.Limb == p.Key) && p.Value != VgLimbChoice.Normal && Enum.IsDefined(p.Value))
            .ToDictionary();
        OrganChoices = OrganChoices
            .Where(p => Organs.Contains(p.Key) && p.Value != VgOrganChoice.Normal && Enum.IsDefined(p.Value))
            .ToDictionary();

        if (Underwear < 0 || Underwear >= UnderwearCount)
            Underwear = 0;
        if (!Enum.IsDefined(Backpack))
            Backpack = VgBackpackChoice.Backpack;
        if (!Enum.IsDefined(Relation))
            Relation = VgNanotrasenRelation.Neutral;
        if (!Enum.IsDefined(BankSecurity))
            BankSecurity = VgBankSecurity.Zero;

        WageRatio = Math.Clamp(WageRatio, 0, 100);
        // Whether a title is one of the job's is checked where it is used (VgJobPrototype.TitleOf).
        JobTitles = JobTitles
            .Where(p => p.Key.Length <= MaxJobTitleLength && p.Value is { Length: > 0 and <= MaxJobTitleLength })
            .Take(MaxJobTitles)
            .ToDictionary();
        MedicalRecord = CleanRecord(MedicalRecord);
        SecurityRecord = CleanRecord(SecurityRecord);
        EmploymentRecord = CleanRecord(EmploymentRecord);
    }

    private static string CleanRecord(string? text)
    {
        text = FormattedMessage.RemoveMarkupPermissive(text ?? string.Empty);
        return text.Length > MaxRecordLength ? text[..MaxRecordLength] : text;
    }

    public VgCharacterSettings Clone()
    {
        var clone = (VgCharacterSettings) MemberwiseClone();
        clone.LimbChoices = new Dictionary<string, VgLimbChoice>(LimbChoices);
        clone.OrganChoices = new Dictionary<string, VgOrganChoice>(OrganChoices);
        clone.JobTitles = new Dictionary<string, string>(JobTitles);
        return clone;
    }

    public bool Equals(VgCharacterSettings? other)
    {
        return other != null &&
               Disabilities == other.Disabilities &&
               SameChoices(LimbChoices, other.LimbChoices) &&
               SameChoices(OrganChoices, other.OrganChoices) &&
               Underwear == other.Underwear &&
               Backpack == other.Backpack &&
               Relation == other.Relation &&
               MedicalRecord == other.MedicalRecord &&
               SecurityRecord == other.SecurityRecord &&
               EmploymentRecord == other.EmploymentRecord &&
               BankSecurity == other.BankSecurity &&
               WageRatio == other.WageRatio &&
               JobTitles.Count == other.JobTitles.Count &&
               JobTitles.All(p => other.JobTitles.TryGetValue(p.Key, out var title) && title == p.Value) &&
               AlwaysRandomName == other.AlwaysRandomName &&
               AlwaysRandomBody == other.AlwaysRandomBody;
    }

    private static bool SameChoices<T>(Dictionary<string, T> a, Dictionary<string, T> b) where T : struct, Enum
    {
        return a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var value) && p.Value.Equals(value));
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as VgCharacterSettings);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Disabilities, LimbChoices.Count, OrganChoices.Count, Underwear, Backpack, Relation, WageRatio);
    }
}
