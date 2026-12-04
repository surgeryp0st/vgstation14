using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Combat;

/// <summary>vg13 resist() while buckled and cuffed: a minute of struggling, then out of the chair.</summary>
[Serializable, NetSerializable]
public sealed partial class VgResistUnbuckleDoAfterEvent : SimpleDoAfterEvent;
