using System.Linq;

namespace Content.Shared._VG.Genetics;

/// <summary>vg13 __DEFINES/dna2.dm and the block maths of dna2.dm.</summary>
public static class VgDna
{
    public const int SeLength = 61;
    public const int UiLength = 13;
    public const int MaxValue = 0xFFF;

    /// <summary>vg13 MONKEYBLOCK: always the last block.</summary>
    public const int MonkeyBlock = SeLength;

    // UI blocks, 1-based as in vg13.
    public const int UiHairR = 1, UiHairG = 2, UiHairB = 3;
    public const int UiBeardR = 4, UiBeardG = 5, UiBeardB = 6;
    public const int UiSkinTone = 7;
    public const int UiEyesR = 8, UiEyesG = 9, UiEyesB = 10;
    public const int UiGender = 11;
    public const int UiBeardStyle = 12, UiHairStyle = 13;

    /// <summary>DNA_DEFAULT_BOUNDS, DNA_HARDER_BOUNDS, DNA_HARD_BOUNDS: off 1..upper, on lower..4095.</summary>
    public static readonly VgDnaBounds Default = new(2049, 2050);
    public static readonly VgDnaBounds Harder = new(3049, 3050);
    public static readonly VgDnaBounds Hard = new(3490, 3500);

    /// <summary>vg13 EncodeDNABlock(): three hex digits.</summary>
    public static string Encode(int value) => Math.Clamp(value, 0, MaxValue).ToString("X3");

    public static string Encode(IEnumerable<int> blocks) => string.Concat(blocks.Select(Encode));

    /// <summary>vg13 map_range() rounded: value of maxValue onto 0..4095.</summary>
    public static int FromRange(float value, float maxValue)
    {
        return (int) MathF.Round(Math.Clamp(value / Math.Max(maxValue, 1), 0, 1) * MaxValue);
    }

    /// <summary>vg13 GetUIValueRange(): 0..4095 onto 0..maxValue.</summary>
    public static int ToRange(int value, float maxValue)
    {
        return (int) MathF.Round(value / (float) MaxValue * maxValue);
    }
}

/// <summary>A block's activity bounds: off at or below <see cref="OffUpper"/>, on at or above <see cref="OnLower"/>.</summary>
public readonly record struct VgDnaBounds(int OffUpper, int OnLower);
