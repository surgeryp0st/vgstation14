using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Body;

/// <summary>vg13 yank_out_object(): pulling the <see cref="DoAfterArgs.Used"/> item out of the target's limb.</summary>
[Serializable, NetSerializable]
public sealed partial class VgYankOutDoAfterEvent : SimpleDoAfterEvent;
