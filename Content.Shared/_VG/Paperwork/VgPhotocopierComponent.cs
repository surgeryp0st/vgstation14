using Robust.Shared.Serialization;

namespace Content.Shared._VG.Paperwork;

/// <summary>
///     vg13 /obj/machinery/photocopier (photocopier.dm): put a paper in and print up to ten copies of it, one every
///     1.5 s, a unit of toner each; with three or less left the copies come out grey. An empty copier takes a new
///     toner cartridge (40 units).
/// </summary>
[RegisterComponent]
public sealed partial class VgPhotocopierComponent : Component
{
    public const string ContainerId = "copier_paper";

    [DataField]
    public int Toner = 30;

    [DataField]
    public int Copies = 1;

    [DataField]
    public int MaxCopies = 10;

    [DataField]
    public TimeSpan CopyDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>bigscanner1's flick when a paper goes in.</summary>
    [DataField]
    public TimeSpan ScanTime = TimeSpan.FromSeconds(2.8);

    /// <summary>Copies still to print in the current job.</summary>
    public int Printing;

    public TimeSpan NextCopy;

    public TimeSpan? ScanEnd;
}

/// <summary>vg13 /obj/item/device/toner.</summary>
[RegisterComponent]
public sealed partial class VgTonerComponent : Component
{
    [DataField]
    public int Toner = 40;
}

[Serializable, NetSerializable]
public enum VgPhotocopierUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum VgPhotocopierVisuals : byte
{
    Scanning,
}

[Serializable, NetSerializable]
public sealed class VgPhotocopierState(bool hasPaper, int copies, int toner) : BoundUserInterfaceState
{
    public readonly bool HasPaper = hasPaper;
    public readonly int Copies = copies;
    public readonly int Toner = toner;
}

[Serializable, NetSerializable]
public enum VgPhotocopierAction : byte
{
    Copy,
    Remove,
    Less,
    More,
}

[Serializable, NetSerializable]
public sealed class VgPhotocopierMessage(VgPhotocopierAction action) : BoundUserInterfaceMessage
{
    public readonly VgPhotocopierAction Action = action;
}
