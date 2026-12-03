using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Chemistry.Machines;

/// <summary>
///     vg13's ChemMaster 3000 (<c>/obj/machinery/chem_master</c>), or with <see cref="Condi"/> its CondiMaster. The
///     container goes in SS14's beaker slot, the pill bottle in the output slot, and the buffer is the "buffer" solution.
/// </summary>
[RegisterComponent]
public sealed partial class VgChemMasterComponent : Component
{
    /// <summary>vg13 <c>mode</c>: the buffer goes back to the beaker (true) or to disposal.</summary>
    [DataField]
    public bool ToBeaker = true;

    /// <summary>vg13 <c>slurpmode</c>: a tank's reagents go to the container (true) or to the buffer.</summary>
    [DataField]
    public bool SlurpToContainer;

    /// <summary>vg13 <c>pillsprite</c>, 1 to 40.</summary>
    [DataField]
    public int PillSprite = 1;

    /// <summary>The CondiMaster: condiment bottles and packets, no pills or pill bottle.</summary>
    [DataField]
    public bool Condi;

    [DataField]
    public int MaxPillCount = 20;

    [DataField]
    public float MaxPillSize = 50;

    [DataField]
    public float MaxBottleSize = 30;

    /// <summary>vg13 makes up to 4 bottles at once (the CondiMaster one).</summary>
    [DataField]
    public int MaxBottleCount = 4;

    [DataField]
    public int MaxPacketCount = 10;

    [DataField]
    public float PacketSize = 5;

    [DataField]
    public EntProtoId Pill = "VgPill";

    [DataField]
    public EntProtoId Bottle = "VgChemMasterBottle";

    [DataField]
    public EntProtoId CondimentBottle = "VgCondimentBottle";

    [DataField]
    public EntProtoId Packet = "VgCondimentPacket";

    /// <summary>vg13 <c>slurp_types</c>: reagent tanks (by component), buckets and mop buckets (by prototype).</summary>
    [DataField]
    public List<EntProtoId> Slurpable = new() { "Bucket", "MopBucket" };

    [DataField]
    public SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    /// <summary>The empty-buffer chime when making pills.</summary>
    [DataField]
    public SoundSpecifier EmptySound = new SoundPathSpecifier("/Audio/Machines/chime.ogg");

    public TimeSpan LastEmptySound;
}
