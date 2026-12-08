using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Utility;

namespace Content.Shared._VG.Wield;

/// <summary>
///     vg13's TWOHANDABLE on an item that has SS14's <c>Wieldable</c>: wield() needs an empty other hand (nothing is
///     dropped to make room) and a mob that can_wield() (humans), says nothing, and the item stays wielded when its
///     holder switches hands. What the item does about being wielded (vg13 update_wield()) is here too.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgWieldComponent : Component
{
    /// <summary>
    ///     vg13: "You must dual-wield the gun before you can fire it!"
    /// </summary>
    [DataField]
    public bool RequiredToFire;

    /// <summary>
    ///     vg13 changeView(view * this) while wielded: the Hecate's scope. 0: the view stays.
    /// </summary>
    [DataField]
    public float Zoom;

    /// <summary>
    ///     The zoom only works with a telescopic sight on the gun, switched on (the hunting rifle).
    /// </summary>
    [DataField]
    public bool ZoomNeedsScope;

    /// <summary>
    ///     The RSI the wielded in-hand states are in, when they aren't in the item's own (vg13's 64x64 in-hands).
    /// </summary>
    [DataField]
    public ResPath? WieldedSprite;

    /// <summary>
    ///     The wielder's zoom before it was changed (vg13 backup_view).
    /// </summary>
    public Vector2? BackupZoom;

    /// <summary>
    ///     Whose view was changed.
    /// </summary>
    public EntityUid? Zoomed;
}
