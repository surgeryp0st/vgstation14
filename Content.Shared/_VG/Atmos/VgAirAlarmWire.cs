// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos;

/// <summary>vg13's air alarm wires that aren't SS14's (the wire window's status keys).</summary>
[Serializable, NetSerializable]
public enum VgAirAlarmWire : byte
{
    IdScan,
    Syphon,
    Alarm,
}
