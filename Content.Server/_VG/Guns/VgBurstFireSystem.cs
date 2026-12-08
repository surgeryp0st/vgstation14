using System.Numerics;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._VG.Guns;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Guns;

/// <summary>
///     vg13's gatling laser: a shot starts a burst (<see cref="VgBurstFireComponent"/>).
/// </summary>
public sealed class VgBurstFireSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private Content.Shared.Throwing.ThrowingSystem _throwing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<VgBurstFireComponent, GunShotEvent>(OnShot);
        SubscribeLocalEvent<VgBurstFireComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgBurstFireComponent> ent, ref MapInitEvent args)
    {
        // vg13 New(): prob(50) of the other pair of sounds.
        if (ent.Comp.AltGunshot == null || !_random.Prob(0.5f) || !TryComp<GunComponent>(ent, out var gun))
            return;

        _gun.VgSetGunshotSound((ent.Owner, gun), ent.Comp.AltGunshot);
        ent.Comp.EndSound = ent.Comp.AltEndSound ?? ent.Comp.EndSound;
    }

    /// <summary>
    ///     vg13 gatling process_chambered(): the casing drops on the gun's tile and is thrown a tile or two off to the
    ///     side of or behind whoever holds the gun.
    /// </summary>
    private void EjectCasing(Entity<VgBurstFireComponent> ent, EntityUid user)
    {
        if (ent.Comp.Casing is not { } proto)
            return;

        var casing = Spawn(proto, _transform.GetMapCoordinates(ent.Owner));
        var facing = Transform(user).LocalRotation.GetCardinalDir().ToAngle();
        var turn = _random.Pick(new[] { -45, -90, -90, -135, -135 });
        var direction = (facing - Angle.FromDegrees(turn)).ToWorldVec();
        _throwing.TryThrow(casing, direction * _random.Next(1, 3), Content.Shared._VG.Movement.VgTileMovementSystem.DefaultThrowSpeed,
            user, recoil: false, playSound: false);
    }

    private void OnShot(Entity<VgBurstFireComponent> ent, ref GunShotEvent args)
    {
        // The burst's own beams don't come through here.
        if (ent.Comp.Remaining > 0 || !TryComp<GunComponent>(ent, out var gun) || gun.ShootCoordinates is not { } target)
            return;

        EjectCasing(ent, args.User);
        ent.Comp.Remaining = ent.Comp.Shots - 1;
        ent.Comp.Next = _timing.CurTime + ent.Comp.Interval;
        ent.Comp.User = args.User;
        ent.Comp.Target = target;
        EnsureComp<VgActiveBurstComponent>(ent);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<VgActiveBurstComponent, VgBurstFireComponent, GunComponent>();
        while (query.MoveNext(out var uid, out _, out var burst, out var gun))
        {
            while (burst.Remaining > 0 && _timing.CurTime >= burst.Next)
            {
                burst.Next += burst.Interval;
                burst.Remaining--;
                if (Fire((uid, gun), burst))
                    EjectCasing((uid, burst), burst.User);
                else
                    burst.Remaining = 0;
            }

            if (burst.Remaining > 0)
                continue;

            _audio.PlayPvs(burst.EndSound, uid);
            RemCompDeferred<VgActiveBurstComponent>(uid);
        }
    }

    /// <summary>
    ///     One more beam, at a tile next to the target. False if the gun is out of charge or out of its user's hands.
    /// </summary>
    private bool Fire(Entity<GunComponent> gun, VgBurstFireComponent burst)
    {
        var user = burst.User;
        if (!Exists(user) || !burst.Target.IsValid(EntityManager) || Transform(gun).ParentUid != user)
            return false;

        var from = Transform(user).Coordinates;
        var take = new TakeAmmoEvent(1, new List<(EntityUid? Entity, IShootable Shootable)>(), from, user);
        RaiseLocalEvent(gun, take);
        if (take.Ammo.Count == 0)
            return false;

        var offset = new Vector2(_random.Next(-burst.Scatter, burst.Scatter + 1), _random.Next(-burst.Scatter, burst.Scatter + 1));
        _gun.Shoot(gun, take.Ammo, from, burst.Target.Offset(offset), out _, user);
        _audio.PlayPvs(gun.Comp.SoundGunshotModified, gun);
        _gun.VgFirearmRefreshIcon(gun);
        return true;
    }
}
