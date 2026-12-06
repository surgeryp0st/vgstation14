using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/syringe (syringes.dm) on SS14's syringe: stabs on harm intent, breaks,
///     and is drawn with vg13's sprites (plunger by volume, the fill in the reagents' colour, draw/inject while held).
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

    /// <summary>vg13 volume: what the fill and plunger sprites are scaled to.</summary>
    [DataField]
    public float Volume = 15;

    /// <summary>vg13 update_icon()'s round(total_volume, n).</summary>
    [DataField]
    public int RoundTo = 5;

    /// <summary>
    ///     Whether it has a fill overlay and a separate draw/inject overlay; the giant syringe has neither, and its
    ///     state takes a d or i prefix while held.
    /// </summary>
    [DataField]
    public bool Fill = true;
}

[Serializable, NetSerializable]
public enum VgSyringeVisuals : byte
{
    /// <summary>Whether it draws (true) or injects (false).</summary>
    Draw,
    /// <summary>vg13 ismob(loc): the draw/inject overlay shows while a mob has it.</summary>
    Held,
    Broken,
}
