using Robust.Shared.GameStates;

namespace Content.Shared._VG.Surgery;

/// <summary>
///     vg13 /obj/item/tool/suture: the surgical line stitches brute damage, the Synth-Graft grafts burns, a bit at a
///     time, down to three quarters of the limb's broken-bone damage.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgSutureComponent : Component
{
    [DataField]
    public float HealBrute;

    [DataField]
    public float HealBurn;
}
