using Robust.Shared.GameStates;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/glass afterattack(): an open container clicked on the floor splashes it,
///     all of its contents, or with <see cref="Controlled"/> (vg13 controlled_splash, the paint buckets) its transfer
///     amount.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgSplashComponent : Component
{
    [DataField]
    public bool Controlled;
}
