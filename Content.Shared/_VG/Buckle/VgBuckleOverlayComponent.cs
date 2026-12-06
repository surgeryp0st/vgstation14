using Robust.Shared.GameStates;

namespace Content.Shared._VG.Buckle;

/// <summary>
///     vg13 chairs' buckle_overlay: an icon from the chair's own sprite (an armrest, a seatbelt) drawn over whoever is
///     buckled into it, only while someone is.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgBuckleOverlayComponent : Component
{
    [DataField(required: true)]
    public List<string> States = new();

    /// <summary>
    ///     Mobs the client has drawn the overlay on.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> Drawn = new();
}
