using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Surgery;

/// <summary>
///     A vg13 surgical tool: how fast it works and what it sounds like. Which steps it can do, and how well, is in the
///     steps' tool tables (<see cref="VgSurgeryStep.Tools"/>).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgSurgeryToolComponent : Component
{
    /// <summary>
    ///     vg13 toolspeed: the step's duration is multiplied by this.
    /// </summary>
    [DataField]
    public float Speed = 1;

    /// <summary>
    ///     vg13 surgerysound, played when a step starts.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    ///     vg13 is_hot() for tools that are always hot, like the cautery. Lighters and welders answer through SS14's
    ///     <c>IsHotEvent</c>.
    /// </summary>
    [DataField]
    public bool Hot;
}
