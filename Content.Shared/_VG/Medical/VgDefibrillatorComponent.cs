using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13 /obj/item/weapon/melee/defibrillator (defib.dm): ten charges, paddles out to use, revives the dead whose
///     body allows it; emagged, it shocks the living.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgDefibrillatorComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Charges = 10;

    [DataField]
    public int MaxCharges = 10;

    /// <summary>
    ///     vg13 ready: the paddles are out.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Ready;

    [DataField, AutoNetworkedField]
    public bool Emagged;

    /// <summary>
    ///     vg13 defib_delay: 3 seconds of setting up the paddles.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField]
    public SoundSpecifier ShockSound = new SoundPathSpecifier("/Audio/_VG/Items/defib.ogg",
        AudioParams.Default.WithVolume(-6f).WithVariation(0.125f));

    [DataField]
    public SoundSpecifier ToggleSound = new SoundCollectionSpecifier("sparks",
        AudioParams.Default.WithVolume(-2f).WithVariation(0.125f));
}

/// <summary>
///     vg13 /obj/machinery/recharger/defibcharger/wallcharger: a charge back into the defibrillator it holds every
///     machine process.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class VgDefibRechargerComponent : Component
{
    public const string ContainerId = "vg-defib-recharger";

    [DataField]
    public TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextProcess;

    /// <summary>
    ///     vg13 has_beeped: the charge-finished sound plays once per defibrillator.
    /// </summary>
    [DataField]
    public bool HasBeeped;

    [DataField]
    public SoundSpecifier FinishSound = new SoundPathSpecifier("/Audio/_VG/Machines/charge_finish.ogg",
        AudioParams.Default.WithVolume(-6f));
}

[Serializable, NetSerializable]
public enum VgDefibVisuals : byte
{
    /// <summary>
    ///     The icon state vg13's update_icon() picks.
    /// </summary>
    State,
    Emagged,
}

[Serializable, NetSerializable]
public enum VgDefibLayers : byte
{
    Base,
    Emag,
}

[Serializable, NetSerializable]
public enum VgDefibRechargerVisuals : byte
{
    /// <summary>
    ///     0 empty, 1 charging, 2 full.
    /// </summary>
    State,
}

[Serializable, NetSerializable]
public sealed partial class VgDefibDoAfterEvent : SimpleDoAfterEvent;
