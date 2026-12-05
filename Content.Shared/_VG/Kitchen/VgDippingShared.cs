using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>vg13 dipping_sauce update_icon(): empty_dip once the sauce is gone.</summary>
[Serializable, NetSerializable]
public enum VgDippingSauceVisuals : byte
{
    Empty,
}

/// <summary>vg13 chipbasket update_icon(): chipbasket-full past 5 chips, -half with any, -empty.</summary>
[Serializable, NetSerializable]
public enum VgChipBasketVisuals : byte
{
    Fill,
}

[Serializable, NetSerializable]
public enum VgChipBasketFill : byte
{
    Empty,
    Half,
    Full,
}
