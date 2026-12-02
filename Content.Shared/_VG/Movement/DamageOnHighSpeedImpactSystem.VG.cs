using Content.Shared.Damage.Components;
using Content.Shared.Effects;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Shared.Damage.Systems;

public sealed partial class DamageOnHighSpeedImpactSystem
{
    /// <summary>
    ///     VG: a vg13 tile throw hitting something solid. It has no physics velocity or collision, so it brings the
    ///     speed it was thrown at; otherwise as <c>HandleCollide</c>.
    /// </summary>
    public void VgImpact(Entity<DamageOnHighSpeedImpactComponent> ent, float speed)
    {
        var component = ent.Comp;
        if (!HasComp<DamageableComponent>(ent) || speed < component.MinimumSpeed)
            return;

        if (component.LastHit != null && (_gameTiming.CurTime - component.LastHit.Value).TotalSeconds < component.DamageCooldown)
            return;

        component.LastHit = _gameTiming.CurTime;

        if (_robustRandom.Prob(component.StunChance))
            _stun.TryUpdateStunDuration(ent, TimeSpan.FromSeconds(component.StunSeconds));

        var damageScale = component.SpeedDamageFactor * speed / component.MinimumSpeed;
        _damageable.TryChangeDamage(ent.Owner, component.Damage * damageScale);

        var audioParams = component.SoundHit?.Params ?? AudioParams.Default;
        audioParams = audioParams.WithVariation(0.125f).AddVolume(-0.125f);
        _audio.PlayPvs(component.SoundHit, ent, audioParams);
        _color.RaiseEffect(Color.Red, new List<EntityUid> { ent }, Filter.Pvs(ent, entityManager: EntityManager));
    }
}
