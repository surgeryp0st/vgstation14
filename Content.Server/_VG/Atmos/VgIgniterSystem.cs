using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Atmos;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13 igniters, mounted igniters (sparkers) and ignition switches (igniter.dm). See <see cref="VgIgniterComponent"/>.
/// </summary>
public sealed partial class VgIgniterSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    /// <summary>vg13 SS_WAIT_MACHINERY.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SparkCooldown = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SparkFlick = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan SwitchTime = TimeSpan.FromSeconds(5);

    /// <summary>vg13 hotspot_expose(1000, FULL_FLAME) and try_hotspot_expose(1000, MEDIUM_FLAME).</summary>
    private const float Temperature = 1000f;
    private const float FullFlame = 2500f;
    private const float MediumFlame = 250f;

    private const string Sparks = "EffectSparks";
    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/button.ogg");
    private static readonly SoundSpecifier SparkSound = new SoundCollectionSpecifier("sparks");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgIgniterComponent, MapInitEvent>((uid, comp, _) => UpdateIgniter((uid, comp)));
        SubscribeLocalEvent<VgIgniterComponent, PowerChangedEvent>((uid, comp, _) => UpdateIgniter((uid, comp)));
        SubscribeLocalEvent<VgIgniterComponent, InteractHandEvent>(OnIgniterHand);
        SubscribeLocalEvent<VgSparkerComponent, MapInitEvent>((uid, comp, _) => UpdateSparker((uid, comp)));
        SubscribeLocalEvent<VgSparkerComponent, PowerChangedEvent>((uid, comp, _) => UpdateSparker((uid, comp)));
        SubscribeLocalEvent<VgSparkerComponent, InteractUsingEvent>(OnSparkerUsing);
        SubscribeLocalEvent<VgIgnitionSwitchComponent, InteractHandEvent>(OnSwitch);
        SubscribeLocalEvent<VgIgnitionSwitchComponent, InteractUsingEvent>(OnSwitchUsing);
    }

    /// <summary>vg13 igniter attack_hand(): on or off.</summary>
    private void OnIgniterHand(Entity<VgIgniterComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Toggle(ent);
    }

    public void Toggle(Entity<VgIgniterComponent> ent)
    {
        ent.Comp.On = !ent.Comp.On;
        UpdateIgniter(ent);
    }

    private void UpdateIgniter(Entity<VgIgniterComponent> ent)
    {
        _appearance.SetData(ent, VgIgniterVisuals.Lit, ent.Comp.On && _power.IsPowered(ent));
    }

    /// <summary>vg13 sparker attackby(): a screwdriver disconnects it or puts it back.</summary>
    private void OnSparkerUsing(Entity<VgSparkerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, "Screwing"))
            return;
        args.Handled = true;

        ent.Comp.Disabled = !ent.Comp.Disabled;
        var key = ent.Comp.Disabled ? "vg-sparker-disable" : "vg-sparker-reconnect";
        _popup.PopupEntity(Loc.GetString(key + "-self", ("sparker", ent.Owner)), ent, args.User);
        _popup.PopupEntity(Loc.GetString(key + "-others", ("user", args.User), ("sparker", ent.Owner)), ent,
            Filter.PvsExcept(args.User), true);
        UpdateSparker(ent);
    }

    /// <summary>vg13 do_spark(): needs power, a connection and 5 s since the last one.</summary>
    public bool Spark(Entity<VgSparkerComponent> ent)
    {
        var now = _timing.CurTime;
        if (!_power.IsPowered(ent) || ent.Comp.Disabled || now < ent.Comp.LastSpark + SparkCooldown)
            return false;

        ent.Comp.LastSpark = now;
        ent.Comp.FlickEnd = now + SparkFlick;
        _appearance.SetData(ent, VgSparkerVisuals.State, "migniter-spark");
        Spawn(Sparks, Transform(ent).Coordinates);
        _audio.PlayPvs(SparkSound, ent);
        Expose(ent, MediumFlame);
        return true;
    }

    private void UpdateSparker(Entity<VgSparkerComponent> ent)
    {
        var state = ent.Comp.Disabled ? "migniter-d" : _power.IsPowered(ent) ? "migniter" : "migniter-p";
        _appearance.SetData(ent, VgSparkerVisuals.State, state);
    }

    private void OnSwitchUsing(Entity<VgIgnitionSwitchComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Press(ent);
    }

    private void OnSwitch(Entity<VgIgnitionSwitchComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Press(ent);
    }

    /// <summary>
    ///     vg13 ignition_switch attack_hand(): clicks; if powered and not already pressed, sparks every sparker and turns
    ///     every igniter with its id_tag on or off, and stays pressed for 5 s.
    /// </summary>
    public void Press(Entity<VgIgnitionSwitchComponent> ent)
    {
        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-5f));
        if (!_power.IsPowered(ent) || ent.Comp.ActiveUntil != null)
            return;

        ent.Comp.ActiveUntil = _timing.CurTime + SwitchTime;
        _appearance.SetData(ent, VgIgnitionSwitchVisuals.Active, true);

        var sparkers = EntityQueryEnumerator<VgSparkerComponent>();
        while (sparkers.MoveNext(out var uid, out var sparker))
        {
            if (sparker.IdTag == ent.Comp.IdTag)
                Spark((uid, sparker));
        }

        var igniters = EntityQueryEnumerator<VgIgniterComponent>();
        while (igniters.MoveNext(out var uid, out var igniter))
        {
            if (igniter.IdTag == ent.Comp.IdTag)
                Toggle((uid, igniter));
        }
    }

    private void Expose(EntityUid uid, float volume)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid)
            return;
        var tile = _transform.GetGridTilePositionOrDefault((uid, xform));
        _atmos.HotspotExpose(grid, tile, Temperature, volume, uid, soh: true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var igniters = EntityQueryEnumerator<VgIgniterComponent>();
        while (igniters.MoveNext(out var uid, out var igniter))
        {
            if (now < igniter.NextTick)
                continue;
            igniter.NextTick = now + Tick;
            if (igniter.On && _power.IsPowered(uid))
                Expose(uid, FullFlame);
        }

        var sparkers = EntityQueryEnumerator<VgSparkerComponent>();
        while (sparkers.MoveNext(out var uid, out var sparker))
        {
            if (sparker.FlickEnd is { } end && now >= end)
            {
                sparker.FlickEnd = null;
                UpdateSparker((uid, sparker));
            }
        }

        var switches = EntityQueryEnumerator<VgIgnitionSwitchComponent>();
        while (switches.MoveNext(out var uid, out var button))
        {
            if (button.ActiveUntil is { } until && now >= until)
            {
                button.ActiveUntil = null;
                _appearance.SetData(uid, VgIgnitionSwitchVisuals.Active, false);
            }
        }
    }
}
