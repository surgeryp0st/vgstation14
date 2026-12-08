using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 atom slowdown_modifier: something lying on a tile (glue) that multiplies the move delay of whoever stands
///     there (vg13 turf adjust_slowdown()).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgSlowdownModifierComponent : Component
{
    [DataField]
    public float Modifier = 1f;
}
