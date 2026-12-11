namespace Content.Shared._VG.Chemistry.Machines;

public enum VgChemMasterProduct : byte
{
    Pill,
    Bottle,
    Packet,
}

public static class VgChemMaster
{
    /// <summary>vg13 <c>MAX_PILL_SPRITE</c>.</summary>
    public const int PillSprites = 40;

    public const int NameMaxLength = 50;
}
