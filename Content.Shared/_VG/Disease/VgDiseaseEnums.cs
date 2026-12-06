using Robust.Shared.Serialization;

namespace Content.Shared._VG.Disease;

/// <summary>
///     vg13 SPREAD_* flags: how a pathogen gets from one host to the next.
/// </summary>
[Flags, Serializable, NetSerializable]
public enum VgSpread : byte
{
    None = 0,

    /// <summary>
    ///     Can be drawn from the carrier's blood; every natural pathogen has it, and without it there's no curing it.
    /// </summary>
    Blood = 1 << 0,

    /// <summary>
    ///     Touching or bumping into a carrier, or what they touched, may pass it on. Gloves and clothes help.
    /// </summary>
    Contact = 1 << 1,

    /// <summary>
    ///     Carriers breathe out invisible clouds of it, caught by whoever breathes them in.
    /// </summary>
    Airborne = 1 << 2,

    /// <summary>
    ///     Like contact, but only takes hold on someone in a pressure-resistant suit.
    /// </summary>
    Colony = 1 << 3,

    /// <summary>
    ///     Spreads to whoever hears the carrier talk about it.
    /// </summary>
    Memetic = 1 << 4,
}

/// <summary>
///     vg13 EFFECT_DANGER_*: how bad a symptom is.
/// </summary>
[Serializable, NetSerializable]
public enum VgEffectDanger : byte
{
    Helpful = 0,
    Flavor = 1,
    Annoying = 2,
    Hindrance = 3,
    Harmful = 4,
    Deadly = 5,
}

/// <summary>
///     vg13 pathogen forms (/datum/disease2/disease subtypes), each with its own spread and progression numbers.
/// </summary>
[Serializable, NetSerializable]
public enum VgPathogenForm : byte
{
    Virus,
    Bacteria,
    Parasite,
    Prion,
    Fungus,
    Meme,
    AnomalousMeme,
}

/// <summary>
///     vg13 ANTIGEN_* families, used to weigh which antigens a new pathogen rolls.
/// </summary>
[Serializable, NetSerializable]
public enum VgAntigenFamily : byte
{
    Blood,
    Common,
    Rare,
    Alien,
    Special,
}

/// <summary>
///     vg13 antigens: a pathogen carries one or two, and the immune system makes an antibody for each.
/// </summary>
public static class VgAntigens
{
    public const string O = "O";
    public const string A = "A";
    public const string B = "B";
    public const string Rh = "Rh";
    public const string Q = "Q";
    public const string U = "U";
    public const string V = "V";
    public const string M = "M";
    public const string N = "N";
    public const string P = "P";
    public const string X = "X";
    public const string Y = "Y";
    public const string Z = "Z";
    public const string Cult = "C";

    public static readonly string[] BloodFamily = { O, A, B, Rh };
    public static readonly string[] CommonFamily = { Q, U, V };
    public static readonly string[] RareFamily = { M, N, P };
    public static readonly string[] AlienFamily = { X, Y, Z };
    public static readonly string[] SpecialFamily = { Cult };

    /// <summary>
    ///     vg13 all_antigens, in its order (which the immune system's antibody list follows).
    /// </summary>
    public static readonly string[] All = { O, A, B, Rh, Q, U, V, M, N, P, X, Y, Z, Cult };

    public static string[] Family(VgAntigenFamily family)
    {
        return family switch
        {
            VgAntigenFamily.Blood => BloodFamily,
            VgAntigenFamily.Common => CommonFamily,
            VgAntigenFamily.Rare => RareFamily,
            VgAntigenFamily.Alien => AlienFamily,
            _ => SpecialFamily,
        };
    }
}
