using Content.Shared.Actions;
using Content.Shared.Whitelist;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._VG.Guns;

/// <summary>
///     vg13's /obj/item/gun_part (guns/gun_parts.dm): something that goes on a gun.
/// </summary>
[RegisterComponent]
public sealed partial class VgGunPartComponent : Component
{
    [DataField]
    public VgGunPartKind Kind;

    /// <summary>
    ///     vg13 volume_mult on a silencer: the gunshot's volume is divided by this (the loudencer's is under 1).
    /// </summary>
    [DataField]
    public float VolumeMult = 5;

    /// <summary>
    ///     The state drawn on the gun's barrel while this is on it.
    /// </summary>
    [DataField]
    public string? MountedState;
}

public enum VgGunPartKind : byte
{
    Silencer,
    Scope,
    MagwellKit,
}

/// <summary>
///     What vg13 lets be put on a gun (guns/projectile.dm attackby(), RemoveAttach()): a silencer on SILENCECOMP
///     guns, a telescopic sight on SCOPED ones, the magwell expansion kit on guns that refuse some magazines; and
///     whether the gun is silenced as built. MAG_OVERLAYS guns show their magazine.
/// </summary>
[RegisterComponent]
public sealed partial class VgGunPartsComponent : Component
{
    public const string SilencerContainer = "vg_silencer";
    public const string ScopeContainer = "vg_scope";
    public const string MagwellContainer = "vg_magwell";

    /// <summary>
    ///     vg13 silenced = 1: nobody is told the gun was fired, and only the one hit is told so.
    /// </summary>
    [DataField]
    public bool Silenced;

    [DataField]
    public bool SilencerFits;

    /// <summary>
    ///     vg13 silencer_offset: where the mounted silencer is drawn, in pixels. Null: it isn't drawn.
    /// </summary>
    [DataField]
    public Vector2i? SilencerOffset;

    /// <summary>
    ///     Added to the gun's icon state while a silencer is on it.
    /// </summary>
    [DataField]
    public string? SilencerSuffix;

    /// <summary>
    ///     The in-hand prefix while a silencer is on it.
    /// </summary>
    [DataField]
    public string? SilencerHeldPrefix;

    [DataField]
    public bool ScopeFits;

    /// <summary>
    ///     The state, in the gun's own sprite, laid over it while it has a telescopic sight.
    /// </summary>
    [DataField]
    public string? ScopeOverlay;

    /// <summary>
    ///     vg13 actions_types: the gun has a "Wield/Unwield" button while held.
    /// </summary>
    [DataField]
    public bool WieldAction;

    /// <summary>
    ///     vg13 MAG_OVERLAYS: the magazine in the gun is drawn on it.
    /// </summary>
    [DataField]
    public bool MagOverlays;

    /// <summary>
    ///     The sprite the mounted parts and magazines are in (vg13's gun_part.dmi).
    /// </summary>
    [DataField]
    public ResPath? Sprite;

    /// <summary>
    ///     A silencer is on the gun.
    /// </summary>
    public bool HasSilencer;

    /// <summary>
    ///     vg13 play_firesound(): no "X fires the gun!".
    /// </summary>
    public bool Quiet;

    /// <summary>
    ///     vg13 in_chamber.silenced: only the one hit is told.
    /// </summary>
    public bool SilencedShots;

    /// <summary>
    ///     vg13 scope_toggled.
    /// </summary>
    public bool ScopeOn;

    /// <summary>
    ///     vg13 magwellmod: the magazines the gun refused before the kit went in.
    /// </summary>
    public EntityWhitelist? MagwellBlacklist;

    public string? BaseHeldPrefix;

    public EntityUid? ScopeActionEntity;

    public EntityUid? WieldActionEntity;
}

/// <summary>
///     vg13 magoffsetx/magoffsety on a magazine: how a MAG_OVERLAYS gun draws it.
/// </summary>
[RegisterComponent]
public sealed partial class VgGunMagOverlayComponent : Component
{
    [DataField(required: true)]
    public string State = string.Empty;

    [DataField]
    public Vector2i Offset;
}

[Serializable, NetSerializable]
public enum VgGunPartVisuals : byte
{
    Silencer,
    Scope,
    Magazine,
    MagazineX,
    MagazineY,
}

/// <summary>
///     vg13 attack_self() on a gun with nothing left to unload: the silencer comes off.
/// </summary>
[ByRefEvent]
public record struct VgGunRemoveAttachEvent(EntityUid User);

public sealed partial class VgToggleScopeActionEvent : InstantActionEvent;

public sealed partial class VgToggleWieldActionEvent : InstantActionEvent;
