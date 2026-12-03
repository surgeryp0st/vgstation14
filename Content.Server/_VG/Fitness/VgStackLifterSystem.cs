using Content.Server.Popups;
using Content.Shared._VG.Fitness;
using Content.Shared._VG.Status;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Fitness;

/// <summary>vg13 weight machines. See <see cref="VgStackLifterComponent"/>.</summary>
public sealed partial class VgStackLifterSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private static readonly SoundSpecifier SpringSound = new SoundPathSpecifier("/Audio/_VG/Effects/spring.ogg");
    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/_VG/Machines/click.ogg");
    private const int BragCount = 6;
    private const int FinishCount = 4;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgStackLifterComponent, InteractHandEvent>(OnInteractHand);
    }

    private void OnInteractHand(Entity<VgStackLifterComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Use(ent, args.User);
    }

    /// <summary>vg13 attack_hand().</summary>
    public bool Use(Entity<VgStackLifterComponent> ent, EntityUid user)
    {
        if (ent.Comp.User != null)
        {
            _popup.PopupEntity(Loc.GetString("vg-lifter-in-use"), ent, user);
            return false;
        }

        ent.Comp.User = user;
        ent.Comp.LiftsDone = 0;
        ent.Comp.NextLift = _timing.CurTime + ent.Comp.LiftTime;
        _appearance.SetData(ent, VgStackLifterVisuals.InUse, true);

        _status.Stun(user, 4);
        // vg13 forceMove()s you into the dense machine; here the machine's fixture would push you back out.
        var prevent = EnsureComp<PreventCollideComponent>(user);
        prevent.Uid = ent;
        Dirty(user, prevent);
        _transform.SetCoordinates(user, Transform(ent).Coordinates);
        _transform.SetLocalRotation(user, Angle.Zero); // south
        var brag = Loc.GetString($"vg-lifter-brag-{_random.Next(BragCount)}");
        _popup.PopupEntity(Loc.GetString("vg-lifter-brag", ("user", user), ("brag", brag)), user);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgStackLifterComponent>();
        while (query.MoveNext(out var uid, out var lifter))
        {
            if (lifter.User is not { } user || now < lifter.NextLift)
                continue;

            var left = Deleted(user) ||
                !_transform.InRange(Transform(user).Coordinates, Transform(uid).Coordinates, 0.4f);
            if (!left && lifter.LiftsDone < lifter.Lifts)
            {
                lifter.LiftsDone++;
                lifter.NextLift = now + lifter.LiftTime;
                _audio.PlayPvs(SpringSound, user);
                continue;
            }

            // Done, or they got out: it clicks and they feel stronger all the same.
            lifter.User = null;
            _appearance.SetData(uid, VgStackLifterVisuals.InUse, false);
            if (Deleted(user))
                continue;
            if (TryComp<PreventCollideComponent>(user, out var prevent) && prevent.Uid == uid)
                RemComp(user, prevent);
            _audio.PlayPvs(ClickSound, user);
            _popup.PopupEntity(Loc.GetString($"vg-lifter-finish-{_random.Next(FinishCount)}"), user, user);
        }
    }
}
