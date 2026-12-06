using Content.Server._VG.NanoUI;
using Content.Shared._VG.Assemblies;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Server._VG.Assemblies;

/// <summary>
///     vg13's infrared emitter (code/modules/assembly/infrared.dm): switched on, it shines a beam from its tile the
///     way its lens faces, up to the first wall, window, door or machine, and pulses when anything crosses the beam.
///     It shines lying on the floor or from inside something on the floor (a machine whose wire it's on), not from
///     a hand or a bag. The window is vg13's menu.
/// </summary>
public sealed class VgInfraredSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgAssemblySystem _assembly = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string BeamPrototype = "VgInfraredBeam";

    /// <summary>What stops a beam: vg13's dense turfs and objects (walls, windows, closed doors, machines, tables).</summary>
    private const CollisionGroup BlockMask = CollisionGroup.Impassable | CollisionGroup.MidImpassable;

    /// <summary>vg13 processing_objects: the beam is re-emitted on the 2 s object tick; faster here so doors cut it promptly.</summary>
    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(0.5);

    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgInfraredComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgInfraredComponent, VgAssemblyActivateEvent>(OnActivate);
        SubscribeLocalEvent<VgInfraredComponent, VgAssemblySecuredEvent>(OnSecured);
        SubscribeLocalEvent<VgInfraredComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgInfraredComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<VgInfraredComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgInfraredComponent, VgNanoActionEvent>(OnNanoAction);
        SubscribeLocalEvent<VgInfraredBeamComponent, StartCollideEvent>(OnBeamCollide);
        SubscribeLocalEvent<VgInfraredComponent, ComponentStartup>((uid, _, _) =>
        {
            if (TryComp(uid, out VgAssemblyComponent? asm))
                asm.Wires = VgAssemblyWires.Pulse;
        });
    }

    private void OnUseInHand(Entity<VgInfraredComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (TryComp(ent, out VgAssemblyComponent? asm) && !asm.Secured)
            return;
        _nano.Open(ent, args.User);
    }

    /// <summary>vg13 activate(): on or off.</summary>
    private void OnActivate(Entity<VgInfraredComponent> ent, ref VgAssemblyActivateEvent args)
    {
        args.Handled = true;
        if (!TryComp(ent, out VgAssemblyComponent? asm) || !_assembly.TryBaseActivate((ent, asm)))
            return;
        args.Activated = true;
        SetOn(ent, !ent.Comp.On);
        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-5f));
    }

    private void OnSecured(Entity<VgInfraredComponent> ent, ref VgAssemblySecuredEvent args)
    {
        if (!args.Secured)
            SetOn(ent, false);
    }

    private void OnExamined(Entity<VgInfraredComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.On ? "vg-infrared-examine-on" : "vg-infrared-examine-off"));
        args.PushMarkup(Loc.GetString("vg-infrared-examine-dir", ("dir", DirName(ent.Comp.Direction))));
    }

    private void OnShutdown(Entity<VgInfraredComponent> ent, ref ComponentShutdown args)
    {
        ClearBeam(ent);
    }

    private void SetOn(Entity<VgInfraredComponent> ent, bool on)
    {
        ent.Comp.On = on;
        Dirty(ent);
        _appearance.SetData(ent, VgAssemblyVisuals.On, on && ent.Comp.Visible);
        if (!on)
            ClearBeam(ent);
        else
            UpdateBeam(ent);
        _nano.Update(ent);
    }

    private void ClearBeam(Entity<VgInfraredComponent> ent)
    {
        foreach (var beam in ent.Comp.Beam)
        {
            if (!TerminatingOrDeleted(beam))
                QueueDel(beam);
        }
        ent.Comp.Beam.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgInfraredComponent>();
        while (query.MoveNext(out var uid, out var infra))
        {
            if (!infra.On || now < infra.NextRefresh)
                continue;
            infra.NextRefresh = now + Refresh;
            UpdateBeam((uid, infra));
        }
    }

    /// <summary>vg13 process() and /obj/effect/beam emit(): lay the beam out again if its path changed.</summary>
    private void UpdateBeam(Entity<VgInfraredComponent> ent)
    {
        var tiles = BeamTiles(ent);
        if (tiles == null)
        {
            ClearBeam(ent);
            return;
        }

        var (grid, path) = tiles.Value;
        if (path.Count == ent.Comp.Beam.Count)
        {
            var same = true;
            for (var i = 0; i < path.Count && same; i++)
            {
                var beam = ent.Comp.Beam[i];
                var xform = Transform(beam);
                same = !TerminatingOrDeleted(beam) && xform.GridUid == grid.Owner
                    && _map.TileIndicesFor(grid, xform.Coordinates) == path[i];
            }
            if (same)
                return;
        }

        ClearBeam(ent);
        var rotation = ent.Comp.Direction.ToAngle();
        foreach (var tile in path)
        {
            var coords = _map.GridTileToLocal(grid, grid, tile);
            var beam = Spawn(BeamPrototype, coords);
            _transform.SetLocalRotation(beam, rotation);
            var comp = EnsureComp<VgInfraredBeamComponent>(beam);
            comp.Emitter = ent;
            comp.Visible = ent.Comp.Visible;
            Dirty(beam, comp);
            ent.Comp.Beam.Add(beam);
        }
    }

    /// <summary>The emitter's tile and every tile the beam crosses until something dense.</summary>
    private (Entity<MapGridComponent> Grid, List<Vector2i> Tiles)? BeamTiles(Entity<VgInfraredComponent> ent)
    {
        if (!TryComp(ent, out VgAssemblyComponent? asm) || !asm.Secured)
            return null;

        // On the floor, or inside something on the floor that isn't a mob (vg13: a holder, or a machine).
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return null;
        var origin = ent.Owner;
        if (xform.ParentUid != gridUid)
        {
            var parent = xform.ParentUid;
            if (HasComp<MobStateComponent>(parent) || Transform(parent).ParentUid != gridUid)
                return null;
            origin = parent;
        }

        var start = _map.TileIndicesFor(gridUid, grid, Transform(origin).Coordinates);
        var step = ent.Comp.Direction.ToIntVec();
        var tiles = new List<Vector2i> { start };
        var current = start;
        for (var i = 0; i < ent.Comp.MaxRange; i++)
        {
            var next = current + step;
            if (!_map.TryGetTileRef(gridUid, grid, next, out var tileRef) || tileRef.Tile.IsEmpty
                || _turf.IsTileBlocked(gridUid, next, BlockMask, grid))
                break;
            tiles.Add(next);
            current = next;
        }
        return ((gridUid, grid), tiles);
    }

    /// <summary>vg13 /obj/effect/beam/infrared Crossed() and trigger_beam().</summary>
    private void OnBeamCollide(Entity<VgInfraredBeamComponent> ent, ref StartCollideEvent args)
    {
        var other = args.OtherEntity;
        if (HasComp<VgInfraredBeamComponent>(other) || args.OtherBody.BodyType == BodyType.Static)
            return;
        if (!TryComp(ent.Comp.Emitter, out VgInfraredComponent? infra) || !infra.On
            || !TryComp(ent.Comp.Emitter, out VgAssemblyComponent? asm) || !asm.Secured
            || _assembly.OnCooldown((ent.Comp.Emitter, asm)))
            return;

        _assembly.Pulse((ent.Comp.Emitter, asm));
        _vgPopup.Visible(ent.Comp.Emitter, Loc.GetString("vg-assembly-beep"), null, null);
        _assembly.StartCooldown((ent.Comp.Emitter, asm));
    }

    private void OnNanoData(Entity<VgInfraredComponent> ent, ref VgNanoDataEvent args)
    {
        args.Data = new
        {
            On = ent.Comp.On,
            Visible = ent.Comp.Visible,
            Direction = DirName(ent.Comp.Direction),
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnNanoAction(Entity<VgInfraredComponent> ent, ref VgNanoActionEvent args)
    {
        switch (args.Action)
        {
            case "state":
                _assembly.Activate(ent, args.Actor);
                return;
            case "visible":
                ent.Comp.Visible = !ent.Comp.Visible;
                foreach (var beam in ent.Comp.Beam)
                {
                    if (!TryComp(beam, out VgInfraredBeamComponent? comp))
                        continue;
                    comp.Visible = ent.Comp.Visible;
                    Dirty(beam, comp);
                }
                _appearance.SetData(ent, VgAssemblyVisuals.On, ent.Comp.On && ent.Comp.Visible);
                break;
            case "direction" when args.TryGetString("dir", out var dir)
                                  && Enum.TryParse<Direction>(dir, true, out var direction)
                                  && direction is Direction.North or Direction.East or Direction.South or Direction.West:
                ent.Comp.Direction = direction;
                ClearBeam(ent);
                if (ent.Comp.On)
                    UpdateBeam(ent);
                break;
            default:
                return;
        }
        Dirty(ent);
    }

    private string DirName(Direction dir) => Loc.GetString("vg-infrared-dir-" + dir.ToString().ToLowerInvariant());
}
