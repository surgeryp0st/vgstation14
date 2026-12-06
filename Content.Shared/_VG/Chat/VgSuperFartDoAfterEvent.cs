using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Chat;

/// <summary>vg13 M_SUPER_FART: three seconds of gritted teeth before the blast.</summary>
[Serializable, NetSerializable]
public sealed partial class VgSuperFartDoAfterEvent : SimpleDoAfterEvent;
