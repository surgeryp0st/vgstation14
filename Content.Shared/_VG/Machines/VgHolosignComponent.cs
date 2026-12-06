using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Machines;

/// <summary>
///     vg13 /obj/machinery/holosign (holosign.dm): a projector over a door that lights its sign while switched on (and
///     powered). Its switch is the <see cref="VgHolosignSwitchComponent"/> with the same id_tag. The morgue one lights
///     itself while a morgue in its area holds a body with its player still in it (vg13's "morgue4").
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgHolosignComponent : Component
{
    [DataField]
    public string IdTag = "";

    /// <summary>vg13 lit.</summary>
    [DataField]
    public bool Lit;

    /// <summary>vg13 holosign/morgue: lit by the morgues in its area instead of a switch.</summary>
    [DataField]
    public bool Morgue;

    [ViewVariables]
    public TimeSpan NextMorgueCheck;
}

/// <summary>vg13 /obj/machinery/holosign_switch: toggles every holosign with its id_tag.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgHolosignSwitchComponent : Component
{
    [DataField]
    public string IdTag = "";

    [DataField]
    public bool Active;
}

[Serializable, NetSerializable]
public enum VgHolosignVisuals : byte
{
    Lit,
}

[Serializable, NetSerializable]
public enum VgHolosignSwitchVisuals : byte
{
    /// <summary>The switch's state: light0, light1, or light-p without power.</summary>
    State,
}
