namespace Content.Shared._VG.Guns;

/// <summary>
///     vg13 attack_hand() on something its holder has in the other hand: raised on the item when its holder clicks it
///     with an empty active hand, before SS14 moves it over. Handled: it stays where it is.
/// </summary>
[ByRefEvent]
public record struct VgHeldItemClickedEvent(EntityUid User, bool Handled = false);
