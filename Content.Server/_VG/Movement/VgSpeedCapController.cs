using System.Numerics;
using Content.Shared._VG.CCVar;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Physics.Systems;

namespace Content.Server._VG.Movement;

/// <summary>
///     Caps the speed of anything loose that SS14's physics moves (thrown things, things blown by airflow or an
///     explosion) at <c>vg.max_physics_speed</c>, so that nothing skips past a wall or a window between two ticks.
///     Shot projectiles and grids are left alone.
/// </summary>
public sealed class VgSpeedCapController : VirtualController
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private float _cap;
    private readonly List<Entity<PhysicsComponent, TransformComponent>> _bodies = new();

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, VgCCVars.MaxPhysicsSpeed, value => _cap = value, true);
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);
        if (prediction || _cap <= 0)
            return;

        var capSquared = _cap * _cap;
        _bodies.Clear();
        _bodies.AddRange(_physics.AwakeBodies);
        foreach (var (uid, body, _) in _bodies)
        {
            if (body.BodyType != BodyType.Dynamic && body.BodyType != BodyType.KinematicController)
                continue;

            var velocity = body.LinearVelocity;
            if (velocity.LengthSquared() <= capSquared)
                continue;

            if (HasComp<MapGridComponent>(uid) || HasComp<ProjectileComponent>(uid) && !HasComp<ThrownItemComponent>(uid))
                continue;

            _physics.SetLinearVelocity(uid, Vector2.Normalize(velocity) * _cap, body: body);
        }
    }
}
