using Robust.Shared.Serialization;

namespace Content.Shared._VG.Body;

[Serializable, NetSerializable]
public enum VgOrganVisuals : byte
{
    /// <summary>
    ///     vg13 die(): the organ greys out, or shows its dead_icon.
    /// </summary>
    Dead,
}

[Serializable, NetSerializable]
public enum VgOrganVisualLayers : byte
{
    Base,
}
