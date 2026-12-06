// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Silicons;

/// <summary>vg13 loic_remote update_icon(): "batterer" when ready, "battererburnt" while recharging.</summary>
[Serializable, NetSerializable]
public enum VgLoicVisuals : byte
{
    Ready,
}
