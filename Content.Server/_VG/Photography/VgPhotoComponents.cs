// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Server._VG.Photography;

/// <summary>vg13 /obj/item/device/camera: use it on something in view to photograph the tiles around it.</summary>
[RegisterComponent]
public sealed partial class VgCameraComponent : Component
{
    [DataField]
    public int PicturesMax = 10;

    [DataField]
    public int PicturesLeft = 10;

    /// <summary>vg13 on: off for 6.4 seconds after a picture, and for good once the film is out.</summary>
    [DataField]
    public bool On = true;

    /// <summary>vg13 photo_size: 1, 3, 5 or 7 tiles a side.</summary>
    [DataField]
    public int PhotoSize = 3;

    /// <summary>When it comes back on.</summary>
    public TimeSpan? ReadyAt;
}

/// <summary>vg13 /obj/item/device/camera_film: reloads an empty camera.</summary>
[RegisterComponent]
public sealed partial class VgCameraFilmComponent : Component;

/// <summary>vg13 /obj/item/weapon/photo.</summary>
[RegisterComponent]
public sealed partial class VgPhotoComponent : Component
{
    /// <summary>vg13 img: the picture, by its number in <see cref="VgPhotoSystem"/>; 0 for none.</summary>
    public int Image;

    /// <summary>vg13 info: who can be seen on it.</summary>
    public string Info = string.Empty;

    /// <summary>vg13 scribble: written on the back.</summary>
    public string? Scribble;

    [DataField]
    public int PhotoSize = 3;
}
