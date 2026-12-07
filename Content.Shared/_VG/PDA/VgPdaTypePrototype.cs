using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.PDA;

/// <summary>
///     What vg13's PDA_types.dm sets on a PDA type, keyed by entity prototype id and inherited through its parents (as
///     <c>vgClothing</c> is), so SS14's PDA prototypes carry vg13's data without being edited one by one.
/// </summary>
[Prototype("vgPdaType")]
public sealed partial class VgPdaTypePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The Department Messenger groups this PDA is in (vg13 pda_multicaster redirection_list).</summary>
    [DataField]
    public List<string> Departments = new();

    /// <summary>vg13 messenger ttone: what the PDA says when a message comes in.</summary>
    [DataField]
    public string Ttone = "beep";

    /// <summary>vg13 messenger silent: the ringer starts off.</summary>
    [DataField]
    public bool Silent;

    /// <summary>vg13 hidden: not listed by other PDAs.</summary>
    [DataField]
    public bool Hidden;

    /// <summary>vg13 default_cartridge: the cartridge it comes with.</summary>
    [DataField]
    public EntProtoId? Cartridge;

    /// <summary>vg13 accepted_viruses without the Detomatix's (the captain's PDA).</summary>
    [DataField]
    public bool NoDetonate;
}

[Serializable, NetSerializable]
public enum VgPdaVisuals : byte
{
    /// <summary>vg13's pda-r overlay: a message came in.</summary>
    Alert,
}

[Serializable, NetSerializable]
public enum VgPdaTerminalVisuals : byte
{
    /// <summary>vg13's pdaterm-full overlay: a PDA is in the terminal.</summary>
    HasPda,
}

public enum VgPdaTerminalLayers : byte
{
    Pda,
}

public enum VgPdaLayers : byte
{
    Alert,
}
