using Robust.Shared.GameStates;

namespace Content.Shared._VG.Tables;

/// <summary>
///     vg13 /obj/structure/table update_icon(): the icon joins up with tables on the eight tiles around it, unless a
///     directional window stands between them. <see cref="Base"/> is the type's initial icon_state ("table",
///     "woodtable", "reinftable", ...).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgTableIconComponent : Component
{
    [DataField(required: true)]
    public string Base = "table";
}
