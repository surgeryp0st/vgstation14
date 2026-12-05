using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Genetics;

/// <summary>vg13 DNA2_BUF_UI, DNA2_BUF_UE and DNA2_BUF_SE: what a DNA record carries.</summary>
[Flags, Serializable, NetSerializable]
public enum VgDnaBuffer : byte
{
    None = 0,
    UI = 1 << 0,
    UE = 1 << 1,
    SE = 1 << 2,
}

/// <summary>
///     vg13 /datum/dna2/record: a copy of someone's DNA in a console buffer, on a data disk or in an injector.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class VgDnaRecord
{
    [DataField]
    public VgDnaBuffer Types;

    /// <summary>vg13 record name: the buffer's label ("Empty" until something is saved).</summary>
    [DataField]
    public string Name = "Empty";

    [DataField]
    public List<int> UI = new();

    [DataField]
    public List<int> SE = new();

    [DataField]
    public string UniqueEnzymes = string.Empty;

    [DataField]
    public string RealName = string.Empty;

    [DataField]
    public string Species = "Human";

    // vg13 record's cloning data (ckey, mind, times_cloned): server-side only, never sent to clients.

    /// <summary>vg13 R.mind: the mind to put in the clone.</summary>
    [NonSerialized]
    public EntityUid? Mind;

    /// <summary>vg13 R.ckey: the player the record belongs to.</summary>
    [NonSerialized]
    public NetUserId? UserId;

    [DataField]
    public int TimesCloned;

    /// <summary>vg13 R.clown: they were clumsy (M_CLUMSY), and their clone is too.</summary>
    [DataField]
    public bool Clown;

    public bool Empty => Types == VgDnaBuffer.None;

    /// <summary>vg13 GetData()'s type: the blocks an injector made from this record writes.</summary>
    public List<int> Blocks => (Types & VgDnaBuffer.SE) != 0 ? SE : UI;

    public VgDnaRecord Clone()
    {
        return new VgDnaRecord
        {
            Types = Types,
            Name = Name,
            UI = new List<int>(UI),
            SE = new List<int>(SE),
            UniqueEnzymes = UniqueEnzymes,
            RealName = RealName,
            Species = Species,
            Mind = Mind,
            UserId = UserId,
            TimesCloned = TimesCloned,
            Clown = Clown,
        };
    }
}

/// <summary>vg13 /datum/block_label: a coloured tab on an SE block in the DNA modifier console.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class VgBlockLabel
{
    [DataField]
    public string Name = string.Empty;

    [DataField]
    public Color Color = Color.FromHex("#1c1c1c");

    public VgBlockLabel Clone() => new() { Name = Name, Color = Color };
}
