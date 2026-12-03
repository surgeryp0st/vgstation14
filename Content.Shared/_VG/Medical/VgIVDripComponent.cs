using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13 /obj/machinery/iv_drip (iv_drip.dm): a container hung on a stand, dripping into whoever it's attached to, or
///     taking their blood into it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class VgIVDripComponent : Component
{
    public const string ContainerId = "vg-iv-drip-beaker";

    /// <summary>
    ///     vg13 mode: IVDRIP_INJECTING (true) or IVDRIP_DRAWING.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Injecting = true;

    /// <summary>
    ///     vg13 attached: the person the needle is in.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Attached;

    /// <summary>
    ///     The roller bed it's locked to (vg13 locked_to with the bedtoIV category).
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Bed;

    /// <summary>
    ///     vg13 machinery process() every 2 seconds.
    /// </summary>
    [DataField]
    public TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextProcess;

    /// <summary>
    ///     vg13: at most 12 units of blood a process, in vg13 units (a body holds 560).
    /// </summary>
    [DataField]
    public float BloodRate = 12;

    [DataField]
    public SoundSpecifier PingSound = new SoundPathSpecifier("/Audio/_VG/Machines/notify.ogg");

    [DataField]
    public SoundSpecifier BeepSound = new SoundPathSpecifier("/Audio/Machines/buzz-two.ogg");

    [DataField]
    public SoundSpecifier DismantleSound = new SoundPathSpecifier("/Audio/Items/ratchet.ogg");

    [DataField]
    public EntProtoId DismantleSpawn = "SheetSteel1";

    [DataField]
    public int DismantleAmount = 2;
}

/// <summary>
///     vg13 /obj/structure/bed/roller: a bed on wheels that folds into an item and can carry an IV drip.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgRollerBedComponent : Component
{
    /// <summary>
    ///     vg13 roller_type: what it collapses into.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Folded;

    /// <summary>
    ///     The IV drip locked to it.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? IV;

    [DataField]
    public SoundSpecifier LatchSound = new SoundPathSpecifier("/Audio/_VG/Effects/buckle_click.ogg",
        AudioParams.Default.WithVolume(-4f));
}

/// <summary>
///     vg13 attack_self() on a folded roller bed or stasis bag: it's set up where you stand.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgDeployOnUseComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Spawn;
}

/// <summary>
///     vg13 /obj/structure/closet/body_bag/cryobag: closed on someone, it puts them in stasis; once used, opening it
///     ruins it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgStasisBagComponent : Component
{
    /// <summary>
    ///     vg13 used: Life() ticks it has kept someone in stasis.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Used;

    [DataField]
    public EntProtoId UsedSpawn = "VgStasisBagUsed";

    /// <summary>
    ///     vg13 handle_stasis_bag(): no oxygen, so brain damage, and the stasis itself causes genetic damage.
    /// </summary>
    [DataField]
    public float BrainLoss = 0.1f;

    [DataField]
    public float CloneLoss = 0.1f;
}

[Serializable, NetSerializable]
public enum VgIVDripVisuals : byte
{
    /// <summary>
    ///     vg13's icon state: hooked/unhooked and _inject/_draw.
    /// </summary>
    State,

    /// <summary>
    ///     The reagentN filling state, or an empty string for none.
    /// </summary>
    Filling,

    /// <summary>
    ///     The filling's colour, already brightened the way vg13's additive icon blend does.
    /// </summary>
    FillingColor,
}

[Serializable, NetSerializable]
public enum VgIVDripLayers : byte
{
    Base,
    Filling,
}
