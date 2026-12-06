using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>vg13 campfire, stove and fireplace sprites, drawn by the client.</summary>
[Serializable, NetSerializable]
public enum VgCampfireVisuals : byte
{
    /// <summary>The base icon_state, e.g. campfire0, campfire3, stove2, fireplace.</summary>
    State,

    /// <summary>A fireplace's fire overlay: fireplace_fire0..4, or empty.</summary>
    Fire,

    /// <summary>A fireplace's glow overlay, past 150 fuel.</summary>
    Glow,

    /// <summary>A fireplace's stocking, when it holds shoes.</summary>
    Stocking,
}

/// <summary>vg13 cosmic grill: cosmicgrill1 while a pan is on it.</summary>
[Serializable, NetSerializable]
public enum VgCosmicGrillVisuals : byte
{
    Active,
}

[Serializable, NetSerializable]
public sealed partial class VgCampfireWarmDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class VgCampfireScatterDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class VgSpitDismantleDoAfterEvent : SimpleDoAfterEvent;

/// <summary>vg13 animate(alpha = 0, time): the client fades the sprite out over this many seconds.</summary>
[Robust.Shared.GameObjects.RegisterComponent, Robust.Shared.GameStates.NetworkedComponent]
public sealed partial class VgFadeOutComponent : Robust.Shared.GameObjects.Component
{
    [Robust.Shared.Serialization.Manager.Attributes.DataField]
    public float Duration = 30;

    /// <summary>Client time it appeared.</summary>
    [Robust.Shared.ViewVariables.ViewVariables]
    public TimeSpan Start = TimeSpan.Zero;
}

/// <summary>Marks a vg13 campfire, stove or fireplace for the client's campfire visualizer.</summary>
[Robust.Shared.GameObjects.RegisterComponent]
public sealed partial class VgCampfireVisualsComponent : Robust.Shared.GameObjects.Component;

/// <summary>vg13 bunsen_burner update_icon(): bunsen0 off, bunsen1 lit, bunsen-1 with the fuel port open.</summary>
[Serializable, NetSerializable]
public enum VgBunsenVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum VgBunsenState : sbyte
{
    Open = -1,
    Off = 0,
    On = 1,
}

[Serializable, NetSerializable]
public sealed partial class VgBunsenDismantleDoAfterEvent : SimpleDoAfterEvent;
