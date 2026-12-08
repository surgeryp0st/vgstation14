// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Movement;

namespace Content.Shared.Stunnable;

public abstract partial class SharedStunSystem
{
    /// <summary>The VG hook in HandleToggleKnockdown: a vg mob's lie-down key is vg13's rest (server-side).</summary>
    private bool VgRest(EntityUid uid)
    {
        var rest = EntityManager.System<VgRestSystem>();
        if (!rest.Handles(uid))
            return false;
        rest.ToggleRest(uid);
        return true;
    }
}
