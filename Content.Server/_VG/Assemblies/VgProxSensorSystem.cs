using Content.Server._VG.NanoUI;
using Content.Shared._VG.Assemblies;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._VG.Assemblies;

/// <summary>
///     vg13's proximity sensor (code/modules/assembly/proximity.dm): armed, it pulses when a living mob is within its
///     range (a square, 1 to 5 tiles), every 2 s while one is there or only when they come and go. An arming timer
///     counts down to arm it. The window is vg13's menu.
/// </summary>
public sealed class VgProxSensorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgAssemblySystem _assembly = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// <summary>vg13 processing_objects: the 2 s object tick.</summary>
    private static readonly TimeSpan ScanTick = TimeSpan.FromSeconds(2);

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgProxSensorComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgProxSensorComponent, VgAssemblyActivateEvent>(OnActivate);
        SubscribeLocalEvent<VgProxSensorComponent, VgAssemblySecuredEvent>(OnSecured);
        SubscribeLocalEvent<VgProxSensorComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<VgProxSensorComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgProxSensorComponent, VgNanoActionEvent>(OnNanoAction);
    }

    private void OnUseInHand(Entity<VgProxSensorComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (TryComp(ent, out VgAssemblyComponent? asm) && !asm.Secured)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-assembly-unsecured", ("item", ent.Owner)), null);
            return;
        }
        _nano.Open(ent, args.User);
    }

    /// <summary>vg13 activate(): starts or stops the arming countdown.</summary>
    private void OnActivate(Entity<VgProxSensorComponent> ent, ref VgAssemblyActivateEvent args)
    {
        args.Handled = true;
        if (!TryComp(ent, out VgAssemblyComponent? asm) || !_assembly.TryBaseActivate((ent, asm)))
            return;
        ent.Comp.Timing = !ent.Comp.Timing;
        ent.Comp.NextSecond = _timing.CurTime + Second;
        UpdateVisuals(ent);
    }

    /// <summary>vg13 toggle_secure(): unsecured, it stops scanning and timing.</summary>
    private void OnSecured(Entity<VgProxSensorComponent> ent, ref VgAssemblySecuredEvent args)
    {
        if (args.Secured)
            return;
        ent.Comp.Scanning = false;
        ent.Comp.Timing = false;
        UpdateVisuals(ent);
    }

    /// <summary>vg13 Move(): moving the sensor itself sets it off.</summary>
    private void OnMove(Entity<VgProxSensorComponent> ent, ref MoveEvent args)
    {
        if (ent.Comp.Scanning && !args.NewPosition.Equals(args.OldPosition))
            Sense(ent);
    }

    private void UpdateVisuals(Entity<VgProxSensorComponent> ent)
    {
        Dirty(ent);
        _appearance.SetData(ent, VgAssemblyVisuals.Timing, ent.Comp.Timing);
        _appearance.SetData(ent, VgAssemblyVisuals.Scanning, ent.Comp.Scanning);
        _nano.Update(ent);
    }

    /// <summary>vg13 toggle_scan().</summary>
    private void ToggleScan(Entity<VgProxSensorComponent> ent)
    {
        if (!TryComp(ent, out VgAssemblyComponent? asm) || !asm.Secured)
            return;
        ent.Comp.Scanning = !ent.Comp.Scanning;
        ent.Comp.InProximity = false;
        UpdateVisuals(ent);
    }

    /// <summary>vg13 sense(): an armed, secured sensor off cooldown pulses and beeps.</summary>
    private void Sense(Entity<VgProxSensorComponent> ent)
    {
        if (!TryComp(ent, out VgAssemblyComponent? asm) || !asm.Secured || !ent.Comp.Scanning
            || _assembly.OnCooldown((ent, asm)))
            return;
        _assembly.Pulse((ent, asm));
        _vgPopup.Visible(ent, Loc.GetString("vg-assembly-beep"), null, null);
        _assembly.StartCooldown((ent, asm));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgProxSensorComponent>();
        while (query.MoveNext(out var uid, out var sensor))
        {
            // vg13 countdown(): at zero it arms (or disarms) and the time goes back to the default.
            if (sensor.Timing && now >= sensor.NextSecond)
            {
                sensor.NextSecond = now + Second;
                if (sensor.Time > 0)
                {
                    sensor.Time--;
                    Dirty(uid, sensor);
                    _nano.Update(uid);
                }
                else
                {
                    sensor.Timing = false;
                    sensor.Time = sensor.DefaultTime;
                    ToggleScan((uid, sensor));
                }
            }

            if (!sensor.Scanning || now < sensor.NextScan)
                continue;
            sensor.NextScan = now + ScanTick;
            Scan((uid, sensor));
        }
    }

    /// <summary>vg13 process().</summary>
    private void Scan(Entity<VgProxSensorComponent> ent)
    {
        var present = AnyMobInRange(ent);
        if (ent.Comp.ConstantPulse || !ent.Comp.InProximity)
        {
            if (!present)
                return;
            ent.Comp.InProximity = true;
            Sense(ent);
        }
        else if (!present)
        {
            ent.Comp.InProximity = false;
            Sense(ent);
        }
    }

    /// <summary>vg13 range(range, turf): the square of tiles around the sensor's turf.</summary>
    private bool AnyMobInRange(Entity<VgProxSensorComponent> ent)
    {
        var center = _transform.GetMapCoordinates(ent);
        if (center.MapId == MapId.Nullspace)
            return false;

        var range = ent.Comp.Range;
        _mobs.Clear();
        _lookup.GetEntitiesInRange(center, range * 1.5f, _mobs, LookupFlags.Uncontained);
        var cx = (int) MathF.Floor(center.Position.X);
        var cy = (int) MathF.Floor(center.Position.Y);
        foreach (var mob in _mobs)
        {
            var pos = _transform.GetMapCoordinates(mob).Position;
            if (Math.Abs((int) MathF.Floor(pos.X) - cx) <= range && Math.Abs((int) MathF.Floor(pos.Y) - cy) <= range)
                return true;
        }
        return false;
    }

    private void OnNanoData(Entity<VgProxSensorComponent> ent, ref VgNanoDataEvent args)
    {
        var s = ent.Comp;
        args.Data = new
        {
            Timing = s.Timing,
            Time = $"{s.Time / 60}:{s.Time % 60:D2}",
            DefaultTime = $"{s.DefaultTime / 60}:{s.DefaultTime % 60:D2}",
            Range = s.Range,
            Scanning = s.Scanning,
            Constant = s.ConstantPulse,
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnNanoAction(Entity<VgProxSensorComponent> ent, ref VgNanoActionEvent args)
    {
        var s = ent.Comp;
        switch (args.Action)
        {
            case "time":
                _assembly.Activate(ent, args.Actor);
                break;
            case "tp" when args.TryGetInt("d", out var d):
                s.Time = Math.Clamp(s.Time + d, 0, VgAssemblyTimerSystem.MaxTime);
                break;
            case "range" when args.TryGetInt("d", out var d):
                s.Range = Math.Clamp(s.Range + d, 1, 5);
                break;
            case "scanning":
                ToggleScan(ent);
                break;
            case "mode":
                s.ConstantPulse = !s.ConstantPulse;
                break;
            case "default":
                s.DefaultTime = s.Time;
                break;
            default:
                return;
        }
        Dirty(ent);
    }
}
