using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Security;

/// <summary>
///     vg13 /obj/machinery/flasher (flasher.dm): a wall-mounted flashbulb. Set off by its id_tag (the brig cell timers, the
///     AI, a flasher button) or a device link, it blinds and floors every mob that sees it within two tiles, unless their
///     eyes are protected. Wirecutters disconnect the bulb. The portable one sets itself off when someone runs past it
///     while it's wrenched down.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgFlasherComponent : Component
{
    /// <summary>vg13 id_tag: what sets it off.</summary>
    [DataField]
    public string IdTag = "";

    /// <summary>vg13 range, in tiles.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>vg13 strength: Life() ticks of stun and knockdown.</summary>
    [DataField]
    public float Strength = 10f;

    /// <summary>vg13: 15 seconds between flashes.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(15);

    /// <summary>The flash overlay on whoever's flashed.</summary>
    [DataField]
    public TimeSpan FlashDuration = TimeSpan.FromSeconds(2);

    /// <summary>vg13 portable flasher: flashes on its own when someone runs past while it's anchored.</summary>
    [DataField]
    public bool Proximity;

    /// <summary>vg13 disable: the bulb's been disconnected with wirecutters.</summary>
    [DataField]
    public bool Disabled;

    [ViewVariables]
    public TimeSpan? LastFlash;

    /// <summary>When the flick of the flash animation ends.</summary>
    [ViewVariables]
    public TimeSpan? FlickEnd;
}

[Serializable, NetSerializable]
public enum VgFlasherVisuals : byte
{
    Flashing,
}

/// <summary>vg13 /obj/machinery/flasher_button (buttons.dm): sets off every flasher with its id_tag.</summary>
[RegisterComponent]
public sealed partial class VgFlasherButtonComponent : Component
{
    [DataField]
    public string IdTag = "";

    /// <summary>vg13: the button stays pressed five seconds.</summary>
    [ViewVariables]
    public TimeSpan? ActiveUntil;
}

[Serializable, NetSerializable]
public enum VgFlasherButtonVisuals : byte
{
    Active,
}
