using Robust.Shared.GameStates;

namespace Content.Shared._VG.WallMount;

/// <summary>
///     A vg13 wall object (APC, alarm, light fixture, intercom, button, cabinet...): it stands on the floor turf next to
///     the wall and is used by whoever is Adjacent() to that turf - on it or on one of the eight around it - rather than
///     within SS14's reach of its hitbox.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgWallObjectComponent : Component;
