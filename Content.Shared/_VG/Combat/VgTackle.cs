// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Combat;

/// <summary>vg13 ClickOn() in throw mode with an empty hand on disarm intent: doTackle(A). Sent by the clicking client;
/// the tackle is server-side, like all combat.</summary>
[Serializable, NetSerializable]
public sealed class VgTackleRequestEvent(NetCoordinates target) : EntityEventArgs
{
    public readonly NetCoordinates Target = target;
}

/// <summary>vg13 isTackling: thrown at someone, and what it hits on the way is tackled.</summary>
[RegisterComponent]
public sealed partial class VgTacklingComponent : Component
{
    /// <summary>vg13 last_moved before the leap: moved in the second before it, the full-speed tackle.</summary>
    [DataField]
    public bool Running;

    [DataField]
    public TimeSpan Started;
}

/// <summary>vg13 throw_delayer: no tackle before this.</summary>
[RegisterComponent]
public sealed partial class VgTacklerComponent : Component
{
    [DataField]
    public TimeSpan NextTackle;
}
