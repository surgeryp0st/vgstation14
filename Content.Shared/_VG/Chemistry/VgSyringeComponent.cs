using Robust.Shared.GameStates;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/syringe (syringes.dm) on SS14's syringe: stabs on harm intent and breaks.
///     Drawing, injecting, the controls and the sprites are SS14's (the user, 2026-12-06).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgSyringeComponent : Component
{
    /// <summary>vg13 SYRINGE_BROKEN: stabbed with, it can't draw or inject any more.</summary>
    [DataField, AutoNetworkedField]
    public bool Broken;

    /// <summary>vg13 can_stab.</summary>
    [DataField]
    public bool CanStab = true;

    /// <summary>vg13 syringestab(): affecting.take_damage(3).</summary>
    [DataField]
    public float StabDamage = 3;
}
