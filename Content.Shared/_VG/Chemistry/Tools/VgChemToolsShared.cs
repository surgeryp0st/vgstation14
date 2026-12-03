using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Chemistry.Tools;

/// <summary>vg13 thermometer update_icon(): mercury up at 100 C and over, down at 0 C and under.</summary>
[Serializable, NetSerializable]
public enum VgThermometerVisuals : byte
{
    Reading,
}

[Serializable, NetSerializable]
public enum VgThermometerReading : byte
{
    Normal,
    High,
    Low,
}

/// <summary>Taking someone's temperature by the mouth (vg13 do_after 20).</summary>
[Serializable, NetSerializable]
public sealed partial class VgThermometerDoAfterEvent : SimpleDoAfterEvent;
