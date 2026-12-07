// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Photography;

/// <summary>
///     vg13's photography (code/modules/paperwork/photography.dm). vg13's server stacks the icons of what is on the
///     photographed tiles into a picture. Here only clients can draw, so the server keeps a copy of the scene
///     (the floor and a stand-in for each thing, with the look it had) on a hidden map, and whoever looks at the
///     photo has their client draw that copy.
/// </summary>
public static class VgPhotography
{
    /// <summary>vg13 WORLD_ICON_SIZE: pixels a tile on a photo.</summary>
    public const int TilePixels = 32;

    /// <summary>vg13 photo_size: 1x1, 3x3, 5x5 or 7x7 tiles.</summary>
    public static bool ValidSize(int size) => size is 1 or 3 or 5 or 7;

    /// <summary>vg13 /obj/item/weapon/photo/show(): how wide the picture is shown.</summary>
    public static int DisplayLength(int size) => size switch { 5 => 320, 7 => 448, _ => 192 };
}

/// <summary>vg13 /obj/item/device/camera icon_state: "polaroid" until its first picture, then icon_on and icon_off.</summary>
[Serializable, NetSerializable]
public enum VgCameraVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum VgCameraState : byte
{
    New,
    On,
    Off,
}

/// <summary>Server to client: vg13 /obj/item/weapon/photo/show(), the photo's window.</summary>
[Serializable, NetSerializable]
public sealed class VgPhotoShowEvent : EntityEventArgs
{
    /// <summary>The middle of the photo's scene (see the server's VgPhotoSystem); invalid for a blank photo.</summary>
    public NetEntity Scene;
    public string Title = string.Empty;
    public int Size;
    public string? Scribble;
}
