using Robust.Shared.GameStates;

namespace Content.Shared._VG.Lighting;

/// <summary>
///     vg13 light fixture update_icon(): while lit, the fixture is tinted its bulb's brightness_color.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgLightTintComponent : Component;
