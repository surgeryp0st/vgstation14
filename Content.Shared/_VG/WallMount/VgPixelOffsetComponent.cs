using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.WallMount;

/// <summary>
///     vg13 pixel_x/pixel_y: the object stays on its turf and is drawn shifted by this many pixels. Wall objects (APCs,
///     alarms, intercoms, signs, buttons, cabinets) stand on the floor next to the wall and are drawn onto it this way,
///     so they're used from that floor turf, as in vg13.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgPixelOffsetComponent : Component
{
    [DataField, AutoNetworkedField]
    public Vector2 Pixels;
}
