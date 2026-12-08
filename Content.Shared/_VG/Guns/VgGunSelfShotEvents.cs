using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Guns;

/// <summary>
///     vg13 gun attack() on yourself: raised on the gun when its holder clicks themself with it, before the shot.
///     Handled: there is no shot (the gun went in the mouth, or it's Russian roulette).
/// </summary>
[ByRefEvent]
public record struct VgGunSelfShotAttemptEvent(EntityUid User, bool Handled = false);

/// <summary>
///     vg13 do_after(user, src, 40) with the gun in your mouth or against your head.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VgGunSelfShotDoAfterEvent : SimpleDoAfterEvent;
