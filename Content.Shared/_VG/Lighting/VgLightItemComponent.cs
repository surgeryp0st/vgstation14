// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Lighting;

/// <summary>
///     vg13's light tube or bulb (/obj/item/weapon/light, code/modules/power/lighting/lighting.dm), on SS14's
///     <c>LightBulbComponent</c>: it shatters when thrown, crushed or whacked on harm intent, describes its state, counts
///     its switch-ons (which burn it out) and can be rigged with plasma to explode when it lights.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgLightItemComponent : Component
{
    /// <summary>vg13 starting_materials[MAT_GLASS]: what the light replacer spends to build one and recycles.</summary>
    [DataField]
    public int Glass = 100;

    /// <summary>vg13 base_state starting with "he" (high efficiency and smart lights): the light replacer prefers it.</summary>
    [DataField]
    public bool HighEfficiency;

    /// <summary>A smart light: the advanced light replacer sets its colour and brightness.</summary>
    [DataField]
    public bool Smart;

    /// <summary>vg13 switchcount: times it was switched on. Each switch-on burns it out with
    /// prob(min(60, switchcount² × 0.01)).</summary>
    [DataField, AutoNetworkedField]
    public int SwitchCount;

    /// <summary>vg13 rigged: plasma inside, it explodes when it lights.</summary>
    [DataField, AutoNetworkedField]
    public bool Rigged;

    /// <summary>vg13 frequency, for smart lights.</summary>
    [DataField]
    public int Frequency = 1500;

    /// <summary>vg13's shatter sound (sound/effects/Glasshit.ogg, 75).</summary>
    [DataField]
    public SoundSpecifier ShatterSound = new SoundPathSpecifier("/Audio/_VG/Effects/Glasshit.ogg");
}

/// <summary>Raised on a light item when it's switched on in a fixture; the handler may burn it out or break it.</summary>
[ByRefEvent]
public record struct VgLightSwitchOnEvent(EntityUid Fixture, EntityUid? User);

/// <summary>Raised on a light bulb when SS14's LightBulb state (normal, broken, burned) changes.</summary>
[ByRefEvent]
public record struct VgLightStateChangedEvent;
