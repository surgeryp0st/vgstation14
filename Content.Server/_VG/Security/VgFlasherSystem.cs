using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Security;
using Content.Shared._VG.Status;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Examine;
using Content.Shared.Flash;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._VG.Security;

/// <summary>
///     vg13 flashers (flasher.dm) and flasher buttons (buttons.dm). See <see cref="VgFlasherComponent"/>.
/// </summary>
public sealed partial class VgFlasherSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    private static readonly SoundSpecifier FlashSound = new SoundPathSpecifier("/Audio/Weapons/flash.ogg");
    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/button.ogg");
    private static readonly TimeSpan FlickTime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ButtonTime = TimeSpan.FromSeconds(5);

    /// <summary>vg13 GLIDE_SIZE_OF_A_WALKING_HUMAN as a step time: a walking human's 4-decisecond step.</summary>
    private static readonly TimeSpan WalkingStep = TimeSpan.FromSeconds(0.4);

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFlasherComponent, SignalReceivedEvent>(OnSignal);
        SubscribeLocalEvent<VgFlasherComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgFlasherButtonComponent, InteractHandEvent>(OnButton);
    }

    private void OnSignal(Entity<VgFlasherComponent> ent, ref SignalReceivedEvent args)
    {
        Flash(ent);
    }

    /// <summary>vg13 attackby(): wirecutters disconnect or reconnect the flashbulb.</summary>
    private void OnInteractUsing(Entity<VgFlasherComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, "Cutting"))
            return;
        args.Handled = true;

        ent.Comp.Disabled = !ent.Comp.Disabled;
        var key = ent.Comp.Disabled ? "disconnect" : "connect";
        _popup.PopupEntity(Loc.GetString($"vg-flasher-{key}-self", ("flasher", ent.Owner)), ent, args.User);
        _popup.PopupEntity(Loc.GetString($"vg-flasher-{key}-others", ("user", args.User), ("flasher", ent.Owner)), ent,
            Filter.PvsExcept(args.User), true, PopupType.MediumCaution);
    }

    private void OnButton(Entity<VgFlasherButtonComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-5f));
        if (!_power.IsPowered(ent.Owner) || ent.Comp.ActiveUntil != null)
            return;

        ent.Comp.ActiveUntil = _timing.CurTime + ButtonTime;
        _appearance.SetData(ent, VgFlasherButtonVisuals.Active, true);
        FlashTag(ent.Comp.IdTag);
    }

    /// <summary>Sets off every flasher with this id_tag, as vg13's buttons, brig timers and the AI do.</summary>
    public void FlashTag(string idTag)
    {
        if (idTag == "")
            return;

        var query = EntityQueryEnumerator<VgFlasherComponent>();
        while (query.MoveNext(out var uid, out var flasher))
        {
            if (flasher.IdTag == idTag)
                Flash((uid, flasher));
        }
    }

    /// <summary>vg13 flash().</summary>
    public bool Flash(Entity<VgFlasherComponent> ent)
    {
        var now = _timing.CurTime;
        if (!_power.IsPowered(ent.Owner))
            return false;
        if (ent.Comp.Disabled || ent.Comp.LastFlash is { } last && now < last + ent.Comp.Cooldown)
            return false;

        _audio.PlayPvs(FlashSound, ent);
        ent.Comp.LastFlash = now;
        ent.Comp.FlickEnd = now + FlickTime;
        _appearance.SetData(ent, VgFlasherVisuals.Flashing, true);

        // vg13: every mob that can see it within range.
        var xform = Transform(ent);
        var source = _transform.GetMapCoordinates(ent.Owner);
        _mobs.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, ent.Comp.Range + 0.5f, _mobs);
        foreach (var mob in _mobs)
        {
            if (!_examine.InRangeUnOccluded(mob.Owner, source, ent.Comp.Range + 0.5f))
                continue;

            // vg13 eyecheck(): sunglasses, welding masks and the like keep the stun off (SS14's flash protection).
            var attempt = new FlashAttemptEvent(mob, null, ent);
            RaiseLocalEvent(mob, ref attempt, true);
            if (attempt.Cancelled)
                continue;

            _flash.Flash(mob, null, ent, ent.Comp.FlashDuration, 1f, displayPopup: false);
            _status.Knockdown(mob, ent.Comp.Strength);
            _status.Stun(mob, ent.Comp.Strength);
        }

        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var query = EntityQueryEnumerator<VgFlasherComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var flasher, out var xform))
        {
            if (flasher.FlickEnd is { } end && now >= end)
            {
                flasher.FlickEnd = null;
                _appearance.SetData(uid, VgFlasherVisuals.Flashing, false);
            }

            // vg13 portable HasProximity(): someone moving faster than a walking human, next to it, while it's anchored.
            if (!flasher.Proximity || !xform.Anchored || flasher.Disabled ||
                flasher.LastFlash is { } last && now < last + flasher.Cooldown)
                continue;

            _mobs.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, 1.5f, _mobs);
            foreach (var mob in _mobs)
            {
                if (!TryComp<VgGlideComponent>(mob, out var glide) || glide.Start < now - TimeSpan.FromSeconds(frameTime) ||
                    glide.Duration >= WalkingStep)
                    continue;

                Flash((uid, flasher));
                break;
            }
        }

        var buttons = EntityQueryEnumerator<VgFlasherButtonComponent>();
        while (buttons.MoveNext(out var uid, out var button))
        {
            if (button.ActiveUntil is not { } until || now < until)
                continue;
            button.ActiveUntil = null;
            _appearance.SetData(uid, VgFlasherButtonVisuals.Active, false);
        }
    }
}
