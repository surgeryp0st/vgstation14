using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 do_attack_animation(target, tool): sent by the server to everyone who can see it when an attack happens. Each
///     client draws it as its player's attack animation setting says (<c>vg.attack_animation</c>): a see-through copy
///     of the tool sliding onto the target (vg13's default), the attacker's sprite bumping towards the target, or none.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgAttackAnimationEvent(NetEntity attacker, NetEntity target, NetEntity tool, Vector2 direction) : EntityEventArgs
{
    public readonly NetEntity Attacker = attacker;
    public readonly NetEntity Target = target;

    /// <summary>
    ///     What hit: the item, or for an unarmed attack the attacker (vg13 passes the mob itself).
    /// </summary>
    public readonly NetEntity Tool = tool;

    /// <summary>vg13 get_dir(attacker, target) as -1, 0 or 1 on each axis, from the server's positions.</summary>
    public readonly Vector2 Direction = direction;
}
