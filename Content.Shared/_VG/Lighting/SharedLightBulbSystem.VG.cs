// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Lighting;
using Content.Shared.Light.Components;

namespace Content.Shared.Light.EntitySystems;

public abstract partial class SharedLightBulbSystem
{
    /// <summary>vg13's lights shatter on landing with their own message (VgLightItemSystem), not SS14's.</summary>
    private bool VgShattersItself(EntityUid uid) => HasComp<VgLightItemComponent>(uid);

    private void VgStateChanged(EntityUid uid)
    {
        var ev = new VgLightStateChangedEvent();
        RaiseLocalEvent(uid, ref ev);
    }
}

public abstract partial class SharedPoweredLightSystem
{
    /// <summary>vg13's fixtures (VgLightFixtureSystem, server-side) handle a hand on them.</summary>
    private bool VgHandledByFixture(EntityUid uid) => HasComp<VgLightFixtureComponent>(uid);

    /// <summary>vg13 light update(): a bulb switching on counts the switch and may burn out or explode. True when it
    /// no longer lights.</summary>
    private bool VgSwitchOn(EntityUid fixture, EntityUid bulb, LightBulbComponent comp, EntityUid? user)
    {
        if (!HasComp<VgLightItemComponent>(bulb))
            return false;
        var ev = new VgLightSwitchOnEvent(fixture, user);
        RaiseLocalEvent(bulb, ref ev);
        return comp.State != LightBulbState.Normal;
    }
}
