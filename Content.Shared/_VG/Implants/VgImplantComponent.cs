using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Implants;

/// <summary>
///     vg13 /obj/item/weapon/implant: what every vg13 implant has on top of SS14's subdermal implant.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgImplantComponent : Component
{
    /// <summary>
    ///     vg13 _color: the colour of the glass case it sits in (b, r or o).
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Color = "b";

    /// <summary>
    ///     vg13 malfunction. A permanently broken (melted) implant does nothing and won't go in.
    /// </summary>
    [DataField, AutoNetworkedField]
    public VgImplantMalfunction Malfunction;

    /// <summary>
    ///     vg13 handle_removal(): <c>makeunusable(probability)</c>, in percent.
    /// </summary>
    [DataField]
    public float BreakOnRemoval;

    /// <summary>
    ///     vg13 peace implant: it always dies when taken out (its meltdown()).
    /// </summary>
    [DataField]
    public bool DenatureOnRemoval;

    /// <summary>
    ///     vg13 emp_act(severity 1): the chance it melts down (tracking implants).
    /// </summary>
    [DataField]
    public float EmpMeltdown;

    /// <summary>
    ///     vg13 implanted(): what the host is told when it goes in.
    /// </summary>
    [DataField]
    public LocId? ImplantedMessage;

    /// <summary>
    ///     vg13 get_data(): what an implant pad shows.
    /// </summary>
    [DataField]
    public LocId Data = "vg-implant-data-none";

    /// <summary>
    ///     vg13 implanted(implanter): whoever is putting it in right now.
    /// </summary>
    [ViewVariables]
    public EntityUid? Implanter;
}

[Serializable, NetSerializable]
public enum VgImplantMalfunction : byte
{
    None,
    Temporary,
    Permanent,
}

[Serializable, NetSerializable]
public enum VgImplantVisuals : byte
{
    Melted,
}
