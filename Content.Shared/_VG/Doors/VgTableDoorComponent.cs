using Robust.Shared.GameStates;

namespace Content.Shared._VG.Doors;

/// <summary>
///     vg13 /obj/machinery/door/table (table.dm): a table that opens. A click opens or shuts it (with access, if it has
///     any); walking into it opens it and it shuts again 2 s later. Shut, it blocks like a table.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgTableDoorComponent : Component
{
    /// <summary>vg13 Bumped(): spawn(2 SECONDS) close().</summary>
    [DataField]
    public TimeSpan BumpCloseDelay = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public TimeSpan? CloseAt;
}
