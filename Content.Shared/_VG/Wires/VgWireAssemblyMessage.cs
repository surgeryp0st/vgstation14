using Robust.Shared.Serialization;

namespace Content.Shared._VG.Wires;

/// <summary>vg13's "Attach Assembly" / "Detach Assembly" link on a wire.</summary>
[Serializable, NetSerializable]
public sealed class VgWireAssemblyMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}
