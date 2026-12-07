// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Doors;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Doors.Systems;

public abstract partial class SharedDoorSystem
{
    /// <summary>
    ///     vg13 <c>/obj/proc/allowed()</c> for a door with <c>req_access_dir</c>: null when the user stands on a side
    ///     that is checked (or the door has no such rule), otherwise whether they get through unchecked.
    /// </summary>
    private bool? VgAccessFromSide(EntityUid uid, EntityUid user)
    {
        if (!TryComp<VgAccessDirComponent>(uid, out var comp) || comp.Dir == DirectionFlag.None)
            return null;

        var door = Transform(uid);
        var mob = Transform(user);
        if (door.ParentUid != mob.ParentUid)
            return null;

        // Whole tiles, as vg13 compares x and y.
        var dx = MathF.Round(mob.LocalPosition.X - door.LocalPosition.X);
        var dy = MathF.Round(mob.LocalPosition.Y - door.LocalPosition.Y);
        var onSide = (comp.Dir & DirectionFlag.North) != 0 && dy > 0 ||
                     (comp.Dir & DirectionFlag.South) != 0 && dy < 0 ||
                     (comp.Dir & DirectionFlag.East) != 0 && dx > 0 ||
                     (comp.Dir & DirectionFlag.West) != 0 && dx < 0;
        return onSide ? null : comp.NotDir;
    }
}
