// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Areas;
using Content.Server.Light.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.WallMount;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Power;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._VG.WallMount;

/// <summary>vg13 light switches (lightswitch.dm). See <see cref="VgLightSwitchComponent"/>.</summary>
public sealed partial class VgLightSwitchSystem : EntitySystem
{
    [Dependency] private VgAreaSystem _areas = default!;
    [Dependency] private PoweredLightSystem _lights = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/_VG/Misc/click.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgLightSwitchComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgLightSwitchComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgLightSwitchComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<VgLightSwitchComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<VgLightSwitchComponent> ent, ref MapInitEvent args)
    {
        // vg13 New(): name = "[area name] light switch".
        if (_areas.GetArea(ent) is { Name.Length: > 0 } area)
            _meta.SetEntityName(ent, Loc.GetString("vg-light-switch-name", ("area", area.Name)));
        UpdateAppearance(ent);
    }

    private void OnExamined(Entity<VgLightSwitchComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.On ? "vg-light-switch-examine-on" : "vg-light-switch-examine-off"));
    }

    private void OnPowerChanged(Entity<VgLightSwitchComponent> ent, ref PowerChangedEvent args)
    {
        UpdateAppearance(ent);
    }

    private void OnInteractHand(Entity<VgLightSwitchComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Toggle(ent);
    }

    /// <summary>vg13 toggle_switch(): every switch and light of the area to the new state.</summary>
    public void Toggle(Entity<VgLightSwitchComponent> ent, bool? state = null, bool playSound = true)
    {
        var on = state ?? !ent.Comp.On;
        if (playSound)
            _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-5f));

        var area = _areas.GetArea(ent);
        if (area == null)
        {
            ent.Comp.On = on;
            UpdateAppearance(ent);
            return;
        }

        var switches = EntityQueryEnumerator<VgLightSwitchComponent>();
        while (switches.MoveNext(out var uid, out var comp))
        {
            if (uid != ent.Owner && _areas.GetArea(uid) != area)
                continue;
            comp.On = on;
            UpdateAppearance((uid, comp));
        }

        var lights = EntityQueryEnumerator<PoweredLightComponent>();
        while (lights.MoveNext(out var uid, out var light))
        {
            if (_areas.GetArea(uid) == area)
                _lights.SetState(uid, on, light);
        }
    }

    /// <summary>vg13 has_power(): a light put up in an area whose switch is off stays dark.</summary>
    public void LightPutUp(EntityUid uid)
    {
        if (!TryComp<PoweredLightComponent>(uid, out var light))
            return;
        var ent = new Entity<PoweredLightComponent>(uid, light);
        VgArea? area = null;
        var switches = EntityQueryEnumerator<VgLightSwitchComponent>();
        while (switches.MoveNext(out var switchUid, out var comp))
        {
            if (comp.On)
                continue;
            area ??= _areas.GetArea(ent);
            if (area == null)
                return;
            if (_areas.GetArea(switchUid) == area)
            {
                _lights.SetState(ent, false, ent.Comp);
                return;
            }
        }
    }

    private void UpdateAppearance(Entity<VgLightSwitchComponent> ent)
    {
        var state = !_power.IsPowered(ent) ? VgLightSwitchState.Unpowered
            : ent.Comp.On ? VgLightSwitchState.On : VgLightSwitchState.Off;
        _appearance.SetData(ent, VgLightSwitchVisuals.State, state);
    }
}
