using Content.Shared.DoAfter;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Robotics;

/// <summary>
///     vg13 exosuits: a pilot's clicks are the exosuit's (vg13 /obj/mecha/click_action()). The server acts on them; the
///     client only keeps SS14's hand interaction from running instead.
/// </summary>
public abstract class SharedVgMechSystem : EntitySystem
{
    /// <summary>
    ///     Whether <paramref name="user"/> pilots an exosuit, which then handles the click (on the server).
    /// </summary>
    public bool TryPilotClick(EntityUid user, EntityCoordinates coordinates, EntityUid? target)
    {
        if (!TryComp<VehicleOperatorComponent>(user, out var op) || op.Vehicle is not { } mech ||
            !TryComp<VgMechComponent>(mech, out var comp))
        {
            return false;
        }

        PilotClick(user, (mech, comp), coordinates, target);
        return true;
    }

    protected virtual void PilotClick(EntityUid pilot, Entity<VgMechComponent> mech, EntityCoordinates coordinates, EntityUid? target)
    {
    }
}

[Serializable, NetSerializable]
public sealed partial class VgMechSalvageWeldDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class VgMechSalvageCutDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class VgMechSalvagePryDoAfterEvent : SimpleDoAfterEvent;
