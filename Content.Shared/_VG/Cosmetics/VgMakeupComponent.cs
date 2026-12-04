using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Cosmetics;

/// <summary>
///     vg13 human lip_style, eye_style and face_style: makeup drawn on the face (makeup.dmi), until wiped off with
///     paper. Added the first time someone's made up. See <see cref="VgMakeupSystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgMakeupComponent : Component
{
    /// <summary>vg13 lip_style: red, purple, jade, black or blue.</summary>
    [DataField, AutoNetworkedField]
    public string? Lips;

    /// <summary>vg13 eye_style: black, jade or purple.</summary>
    [DataField, AutoNetworkedField]
    public string? Eyes;

    /// <summary>vg13 face_style: pallor, zombie, alien or devil.</summary>
    [DataField, AutoNetworkedField]
    public string? Face;
}

public enum VgCosmeticKind : byte
{
    Lipstick,
    Eyeshadow,
    FacePaint,
}

/// <summary>
///     vg13 cosmetics.dm: a lipstick (twisted open in hand before use), an eyeshadow brush, or a face paint spray (its
///     dial cycles the pattern). Used on a human it makes them up, which takes two seconds on someone else.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgCosmeticComponent : Component
{
    [DataField(required: true)]
    public VgCosmeticKind Kind;

    /// <summary>vg13 colour: the lipstick or eyeshadow colour.</summary>
    [DataField, AutoNetworkedField]
    public string Colour = "red";

    /// <summary>vg13 lipstick/random and eyeshadow/random: one of these colours, picked at round start.</summary>
    [DataField]
    public List<string>? RandomColours;

    /// <summary>vg13 lipstick open.</summary>
    [DataField, AutoNetworkedField]
    public bool Open;

    /// <summary>vg13 facepaint_spray selected_pattern, an index into <see cref="VgMakeupSystem.FacePaintPatterns"/>.</summary>
    [DataField, AutoNetworkedField]
    public int Pattern;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);
}

[Serializable, NetSerializable]
public sealed partial class VgCosmeticDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Wiping makeup off someone with paper (vg13 do_after 10): which makeup, by vg13 zone.</summary>
[Serializable, NetSerializable]
public sealed partial class VgMakeupWipeDoAfterEvent : SimpleDoAfterEvent
{
    [DataField]
    public string Zone = "";
}
