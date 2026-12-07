using Content.Shared._VG.Body;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Disease;

/// <summary>
///     Helpers vg13 effects use: delayed parts (vg13 spawn()/sleep()), and checks on the host.
/// </summary>
public sealed partial class VgDiseaseSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    private readonly List<(TimeSpan At, EntityUid Mob, Action Action)> _later = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    /// <summary>
    ///     vg13 spawn(delay): runs <paramref name="action"/> later, if <paramref name="mob"/> is still around.
    /// </summary>
    public void After(TimeSpan delay, EntityUid mob, Action action)
    {
        _later.Add((_timing.CurTime + delay, mob, action));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateClouds();
        SweepContaminatedItems();
        UpdateHud();

        if (_later.Count == 0)
            return;

        var now = _timing.CurTime;
        for (var i = _later.Count - 1; i >= 0; i--)
        {
            var (at, mob, action) = _later[i];
            if (at > now)
                continue;

            _later.RemoveAt(i);
            if (!TerminatingOrDeleted(mob))
                action();
        }
    }

    /// <summary>
    ///     vg13 ishuman(): a vg body (not a monkey or an animal).
    /// </summary>
    public bool IsHuman(EntityUid uid)
    {
        return HasComp<VgBodyComponent>(uid) && _species.Get(uid) is { } species && !species.ID.Contains("Monkey");
    }

    /// <summary>
    ///     vg13 NO_SKIN species.
    /// </summary>
    public bool HasNoSkin(EntityUid uid)
    {
        return _species.Get(uid)?.NoSkin == true;
    }

    /// <summary>
    ///     The closest conscious mob the host can see (vg13 oview()).
    /// </summary>
    public EntityUid? NearestConsciousMob(EntityUid uid, float range = 7)
    {
        _mobs.Clear();
        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, range, _mobs);
        EntityUid? nearest = null;
        var best = float.MaxValue;
        var origin = _transformSystem.GetWorldPosition(uid);
        foreach (var mob in _mobs)
        {
            if (mob.Owner == uid || _mobState.IsIncapacitated(mob) || !_examine.InRangeUnOccluded(uid, mob, range))
                continue;

            var distance = (_transformSystem.GetWorldPosition(mob) - origin).LengthSquared();
            if (distance >= best)
                continue;
            best = distance;
            nearest = mob;
        }

        return nearest;
    }

    /// <summary>
    ///     vg13 vomit(0, 1): throws up at once.
    /// </summary>
    public void Vomit(EntityUid uid)
    {
        var ev = new VgVomitEvent(true);
        RaiseLocalEvent(uid, ref ev);
    }

    public void Damage(EntityUid uid, DamageSpecifier damage)
    {
        _damageable.TryChangeDamage(uid, damage, true);
    }

    [Dependency] private SharedTransformSystem _transformSystem = default!;
}
