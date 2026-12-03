using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Implants;

/// <summary>
///     vg13 implantcase: a glass case holding one implant, swapped with an implanter by using one on it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgImplantCaseComponent : Component
{
    public const string SlotId = "implant";
}

/// <summary>
///     vg13 implantpad: holds a glass case and reads out the implant inside.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgImplantPadComponent : Component
{
    public const string SlotId = "case";
}

[Serializable, NetSerializable]
public enum VgImplantCaseVisuals : byte
{
    /// <summary>
    ///     The loaded implant's colour, or "0" when empty.
    /// </summary>
    Color,
}
