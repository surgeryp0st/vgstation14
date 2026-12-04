using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Botany.Hydroponics;

/// <summary>
///     vg13 /obj/item/claypot (hydro_tools.dm): an empty clay pot. Put it on the floor and use a shovel on a tray
///     next to it, and the plant moves into it (<see cref="VgPottedPlantComponent"/>). Thrown, it may shatter.
///     Server-side.
/// </summary>
[RegisterComponent]
public sealed partial class VgClayPotComponent : Component
{
    /// <summary>vg13 being_potted: a transplant into it is under way.</summary>
    [ViewVariables]
    public bool BeingPotted;

    /// <summary>vg13 throw_impact(): prob(40) to shatter.</summary>
    [DataField]
    public float ShatterChance = 0.4f;

    [DataField]
    public EntProtoId Fragments = "VgClayFragments";

    [DataField]
    public SoundSpecifier ShatterSound = new SoundPathSpecifier("/Audio/_VG/Effects/hit_on_shattered_glass.ogg");

    /// <summary>What a potted plant built from it is.</summary>
    [DataField]
    public EntProtoId Potted = "VgPottedPlantClaypot";
}

/// <summary>
///     vg13 /obj/structure/flora/pottedplant/claypot (flora.dm): a plant transplanted from a tray. It stops aging and
///     can't be harvested; a shovel digs it out again, leaving the empty pot. The client draws the plant as it was.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgPottedPlantComponent : Component
{
    /// <summary>vg13 plant_name: the plant's display name.</summary>
    [DataField, AutoNetworkedField]
    public string PlantName = string.Empty;

    [DataField, AutoNetworkedField]
    public string? PlantRsi;

    [DataField, AutoNetworkedField]
    public string? PlantState;

    /// <summary>vg13 seed.large: the pot is drawn as "claypot-large".</summary>
    [DataField, AutoNetworkedField]
    public bool Large;

    /// <summary>What digging the plant out leaves.</summary>
    [DataField]
    public EntProtoId Pot = "VgClayPot";

    /// <summary>vg13 do_after(user, src, 30).</summary>
    [DataField]
    public TimeSpan DigDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public SoundSpecifier DigSound = new SoundPathSpecifier("/Audio/_VG/Items/shovel.ogg");
}

[Serializable, NetSerializable]
public enum VgPottedPlantLayers : byte
{
    Plant,
}

/// <summary>A shovel on a tray, moving its plant into the clay pot that's <see cref="DoAfterArgs.Used"/>.</summary>
[Serializable, NetSerializable]
public sealed partial class VgTransplantDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A shovel on a potted plant, digging it out.</summary>
[Serializable, NetSerializable]
public sealed partial class VgUnpotDoAfterEvent : SimpleDoAfterEvent;
