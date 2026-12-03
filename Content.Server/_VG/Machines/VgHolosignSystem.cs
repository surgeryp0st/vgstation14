using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Security;
using Content.Shared.Interaction;
using Content.Shared.Morgue;
using Content.Shared.Morgue.Components;
using Content.Shared.Power;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VG.Machines;

/// <summary>
///     vg13 holosigns and holosign switches (holosign.dm). See <see cref="VgHolosignComponent"/>.
/// </summary>
public sealed partial class VgHolosignSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private PointLightSystem _light = default!;

    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/button.ogg");

    /// <summary>How often a morgue sign looks at its morgues (vg13 updates it whenever a morgue changes).</summary>
    private static readonly TimeSpan MorgueCheck = TimeSpan.FromSeconds(2);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgHolosignComponent, PowerChangedEvent>(OnSignPower);
        SubscribeLocalEvent<VgHolosignComponent, MapInitEvent>(OnSignInit);
        SubscribeLocalEvent<VgHolosignSwitchComponent, PowerChangedEvent>(OnSwitchPower);
        SubscribeLocalEvent<VgHolosignSwitchComponent, MapInitEvent>(OnSwitchInit);
        SubscribeLocalEvent<VgHolosignSwitchComponent, InteractHandEvent>(OnSwitch);
    }

    private void OnSignInit(Entity<VgHolosignComponent> ent, ref MapInitEvent args)
    {
        UpdateSign(ent);
    }

    private void OnSignPower(Entity<VgHolosignComponent> ent, ref PowerChangedEvent args)
    {
        UpdateSign(ent);
    }

    private void OnSwitchInit(Entity<VgHolosignSwitchComponent> ent, ref MapInitEvent args)
    {
        UpdateSwitch(ent);
    }

    private void OnSwitchPower(Entity<VgHolosignSwitchComponent> ent, ref PowerChangedEvent args)
    {
        UpdateSwitch(ent);
    }

    /// <summary>vg13 holosign_switch attack_hand().</summary>
    private void OnSwitch(Entity<VgHolosignSwitchComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-5f));
        if (!_power.IsPowered(ent.Owner))
            return;

        ent.Comp.Active = !ent.Comp.Active;
        UpdateSwitch(ent);

        var query = EntityQueryEnumerator<VgHolosignComponent>();
        while (query.MoveNext(out var uid, out var sign))
        {
            if (sign.IdTag == ent.Comp.IdTag)
                Toggle((uid, sign), ent.Comp.Active);
        }
    }

    /// <summary>vg13 toggle(): an unpowered sign ignores it.</summary>
    public void Toggle(Entity<VgHolosignComponent> ent, bool active)
    {
        if (!_power.IsPowered(ent.Owner))
            return;
        ent.Comp.Lit = active;
        UpdateSign(ent);
    }

    /// <summary>vg13 update_icon(): the sign and a light (range 2) while lit and powered.</summary>
    private void UpdateSign(Entity<VgHolosignComponent> ent)
    {
        var on = ent.Comp.Lit && _power.IsPowered(ent.Owner);
        _appearance.SetData(ent, VgHolosignVisuals.Lit, on);
        _light.SetEnabled(ent, on);
    }

    private void UpdateSwitch(Entity<VgHolosignSwitchComponent> ent)
    {
        var state = !_power.IsPowered(ent.Owner) ? "light-p" : ent.Comp.Active ? "light1" : "light0";
        _appearance.SetData(ent, VgHolosignSwitchVisuals.State, state);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        // vg13 holosign/morgue process(): lit while a morgue in its area holds someone who can still be cloned.
        var query = EntityQueryEnumerator<VgHolosignComponent, VgIdTagComponent>();
        while (query.MoveNext(out var uid, out var sign, out var area))
        {
            if (!sign.Morgue || now < sign.NextMorgueCheck)
                continue;
            sign.NextMorgueCheck = now + MorgueCheck;

            var revivable = false;
            var morgues = EntityQueryEnumerator<MorgueComponent, VgIdTagComponent>();
            while (morgues.MoveNext(out var morgue, out _, out var morgueArea))
            {
                if (morgueArea.IdTag != area.IdTag)
                    continue;
                if (_appearance.TryGetData<MorgueContents>(morgue, MorgueVisuals.Contents, out var contents) &&
                    contents == MorgueContents.HasSoul)
                {
                    revivable = true;
                    break;
                }
            }

            Toggle((uid, sign), revivable);
        }
    }
}
