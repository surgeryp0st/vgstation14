using Content.Shared._VG.Body;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 intents, in vg13's cycling order (intent_numeric()).
/// </summary>
[Serializable, NetSerializable]
public enum VgIntent : byte
{
    Help,
    Disarm,
    Grab,
    Harm,
}

/// <summary>
///     vg13 attack_type: what an empty-handed harm-intent click does instead of a punch.
/// </summary>
[Serializable, NetSerializable]
public enum VgAttackType : byte
{
    Normal,
    Kick,
    Bite,
}

/// <summary>
///     vg13 controls: the intent (a_intent) deciding what an empty-handed click on a mob does, and the zone selector
///     (zone_sel) deciding where attacks land. Replaces SS14's combat mode for this mob.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(VgCombatSystem), typeof(VgAimSystem))]
public sealed partial class VgIntentComponent : Component
{
    [DataField, AutoNetworkedField]
    public VgIntent Intent = VgIntent.Help;

    /// <summary>
    ///     vg13 attack_type: kick or bite toggled on.
    /// </summary>
    [DataField, AutoNetworkedField]
    public VgAttackType AttackType = VgAttackType.Normal;

    /// <summary>
    ///     A limb id from <see cref="VgLimbs"/>, or eyes/mouth.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Zone = VgLimbs.Chest;

    /// <summary>
    ///     vg13 attack_delayer: after clicking a mob next to you, no click does anything until then.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextAttack;

    /// <summary>
    ///     vg13 delayNextAttack(): 10 deciseconds for an empty hand, and an item's attack_delay, which is 10 for
    ///     nearly all of them.
    /// </summary>
    [DataField]
    public TimeSpan AttackDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    ///     vg13 client.gun_mode ("Toggle Gun Mode"): clicking someone with a gun aims at them instead of shooting.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool GunMode;

    /// <summary>
    ///     vg13 target_can_move: people held up may walk.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool TargetCanMove;

    /// <summary>
    ///     vg13 target_can_run: people held up may run too (only while they may walk).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool TargetCanRun;

    /// <summary>
    ///     vg13 target_can_click: people held up may use items.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool TargetCanClick;

    /// <summary>
    ///     vg13 in_throw_mode: the next click throws what's in the active hand, and a thrown item that hits this mob is
    ///     caught in an empty active hand.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool ThrowMode;
}

/// <summary>
///     Sent by the HUD throw button and by a click in throw mode: vg13 toggle_throw_mode() (no value),
///     throw_mode_on() or throw_mode_off(). Predicted.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgSetThrowModeEvent(bool? on) : EntityEventArgs
{
    public readonly bool? On = on;
}

/// <summary>
///     vg13's gun mode buttons.
/// </summary>
[Serializable, NetSerializable]
public enum VgAimSetting : byte
{
    GunMode,
    TargetCanMove,
    TargetCanRun,
    TargetCanClick,
}

/// <summary>
///     Sent by a gun mode button: flips that setting. Predicted.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgToggleAimSettingEvent(VgAimSetting setting) : EntityEventArgs
{
    public readonly VgAimSetting Setting = setting;
}

/// <summary>
///     Sent by the HUD kick and bite button: toggles that attack type. Predicted.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgToggleAttackTypeEvent(VgAttackType type) : EntityEventArgs
{
    public readonly VgAttackType Type = type;
}

/// <summary>
///     Sent by the HUD intent selector. Predicted.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgSetIntentEvent(VgIntent intent) : EntityEventArgs
{
    public readonly VgIntent Intent = intent;
}

/// <summary>
///     Sent by the HUD zone selector. Predicted.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgSetZoneEvent(string zone) : EntityEventArgs
{
    public readonly string Zone = zone;
}
