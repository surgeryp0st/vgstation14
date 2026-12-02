using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 /obj/structure/bed/chair/office relaymove(): its rider scoots it forwards slowly (six times their move
///     delay), backwards faster (three times, still facing forwards), and swivels it to face a sideways key.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgOfficeChairComponent : Component;
