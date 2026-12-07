// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Disease;

/// <summary>
///     vg13 /datum/visioneffect/pathogen on science goggles: worn over the eyes and switched on, they show where
///     pathogens are (contaminated items, mobs carrying something that spreads by touch, infected blood and mucus on
///     the floor, airborne clouds).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgPathogenHudComponent : Component
{
    /// <summary>vg13 on: science goggles start switched off.</summary>
    [DataField, AutoNetworkedField]
    public bool On;
}

/// <summary>
///     Something the pathogen HUD marks. Only sent to players whose mob has the HUD on, so nobody else's client knows.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgPathogenMarkComponent : Component
{
    public override bool SessionSpecific => true;

    [DataField, AutoNetworkedField]
    public VgPathogenMark Kind;
}

/// <summary>vg13's pathogen images: pathogen_contact, pathogen_blood (effects.dmi), pathogen_airborne (96x96.dmi).</summary>
[Serializable, NetSerializable]
public enum VgPathogenMark : byte
{
    Contact,
    Blood,
    Airborne,
}
