using System.Linq;
using Content.Server.Administration.Managers;
using Content.Shared._VG.NanoUI;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs;
using Content.Shared.Examine;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Standing;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.NanoUI;

/// <summary>
/// vg NanoUI on the server (vg13's nanoui/nanomanager): sends each viewer its window's data, then
/// only what changed, keeps vg13's status rules, and passes clicks from interactive users to the
/// machine as <see cref="VgNanoActionEvent"/>. See docs/_VG/nanoui.md.
/// </summary>
public sealed partial class VgNanoUiSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>vg13's view(4) for the "can see it" check.</summary>
    private const float ViewRange = 4.5f;

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<VgNanoUiComponent>(VgNanoUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
            subs.Event<VgNanoRequestMessage>(OnRequest);
            subs.Event<VgNanoActionMessage>(OnAction);
        });
    }

    /// <summary>Opens the machine's window for a user (vg13's ui_interact with a new nanoui).</summary>
    public bool Open(EntityUid uid, EntityUid actor)
    {
        return _ui.TryOpenUi(uid, VgNanoUiKey.Key, actor);
    }

    /// <summary>Sends every open window of this machine its data now (vg13's nanomanager.update_uis).</summary>
    public void Update(EntityUid uid, VgNanoUiComponent? comp = null)
    {
        if (!Resolve(uid, ref comp, false))
            return;

        foreach (var actor in comp.Viewers.Keys.ToArray())
        {
            if (comp.Viewers.TryGetValue(actor, out var viewer))
                Refresh((uid, comp), actor, viewer);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgNanoUiComponent>();
        var due = new List<(EntityUid, VgNanoUiComponent, EntityUid, VgNanoViewer)>();
        while (query.MoveNext(out var uid, out var comp))
        {
            foreach (var (actor, viewer) in comp.Viewers)
            {
                if (now >= viewer.NextUpdate)
                    due.Add((uid, comp, actor, viewer));
            }
        }

        foreach (var (uid, comp, actor, viewer) in due)
        {
            if (comp.Viewers.ContainsKey(actor))
                Refresh((uid, comp), actor, viewer);
        }
    }

    private void OnOpened(Entity<VgNanoUiComponent> ent, ref BoundUIOpenedEvent args)
    {
        // Send the data at once: the client opens its window when the click is predicted, before the server
        // knows the viewer, so its VgNanoRequestMessage can arrive too early and be dropped. The request still
        // gets a full resend for a window that opens after this message arrives.
        var viewer = new VgNanoViewer();
        ent.Comp.Viewers[args.Actor] = viewer;
        Refresh(ent, args.Actor, viewer);
    }

    private void OnClosed(Entity<VgNanoUiComponent> ent, ref BoundUIClosedEvent args)
    {
        ent.Comp.Viewers.Remove(args.Actor);
    }

    private void OnRequest(Entity<VgNanoUiComponent> ent, ref VgNanoRequestMessage args)
    {
        if (!ent.Comp.Viewers.TryGetValue(args.Actor, out var viewer))
            return;

        viewer.Data = null;
        Refresh(ent, args.Actor, viewer);
    }

    private void OnAction(Entity<VgNanoUiComponent> ent, ref VgNanoActionMessage args)
    {
        if (!ent.Comp.Viewers.TryGetValue(args.Actor, out var viewer))
            return;

        // As vg13's nanoui Topic(): re-check the status, and only interactive users get through.
        if (GetStatus(ent, args.Actor) != VgNanoStatus.Interactive)
        {
            Refresh(ent, args.Actor, viewer);
            return;
        }

        var ev = new VgNanoActionEvent(args.Actor, args.Action, args.Args);
        RaiseLocalEvent(ent, ref ev);

        if (!ev.NoUpdate && !TerminatingOrDeleted(ent))
            Update(ent, ent.Comp);
    }

    private void Refresh(Entity<VgNanoUiComponent> ent, EntityUid actor, VgNanoViewer viewer)
    {
        var status = GetStatus(ent, actor);
        if (status == VgNanoStatus.Close)
        {
            _ui.CloseUi(ent.Owner, VgNanoUiKey.Key, actor);
            return;
        }

        viewer.NextUpdate = _timing.CurTime + ent.Comp.UpdateInterval;

        var msg = new VgNanoUpdateMessage
        {
            Template = ent.Comp.Template,
            Title = string.IsNullOrEmpty(ent.Comp.Title) ? Name(ent) : ent.Comp.Title,
            Width = ent.Comp.Width,
            Height = ent.Comp.Height,
            Status = status,
            User = Name(actor),
        };

        // A disabled window gets no new data (vg13: no updates while red), except its first.
        if (status == VgNanoStatus.Disabled && viewer.Data != null)
        {
            if (viewer.Status == status)
                return;
            viewer.Status = status;
            _ui.ServerSendUiMessage(ent.Owner, VgNanoUiKey.Key, msg, actor);
            return;
        }

        var data = GetData(ent, actor);
        if (viewer.Data == null)
        {
            msg.Full = data;
        }
        else
        {
            var patches = VgNanoDiff.Diff(viewer.Data, data);
            if (patches.Count == 0 && viewer.Status == status)
                return;
            msg.Patches = patches;
        }

        viewer.Data = data;
        viewer.Status = status;
        _ui.ServerSendUiMessage(ent.Owner, VgNanoUiKey.Key, msg, actor);
    }

    /// <summary>The window's data for this user, from the machine's <see cref="VgNanoDataEvent"/> handler.</summary>
    public VgNanoValue GetData(EntityUid uid, EntityUid actor)
    {
        var ev = new VgNanoDataEvent(actor);
        RaiseLocalEvent(uid, ref ev);
        var value = VgNanoConvert.From(ev.Data, EntityManager);
        return value.Kind == VgNanoKind.Map
            ? value
            : VgNanoValue.Map(new Dictionary<string, VgNanoValue> { ["value"] = value });
    }

    /// <summary>vg13's nanoui_default_status_proc, then <see cref="VgNanoStatusEvent"/>.</summary>
    public VgNanoStatus GetStatus(Entity<VgNanoUiComponent> ent, EntityUid actor)
    {
        var status = DefaultStatus(ent, actor);
        var ev = new VgNanoStatusEvent(actor, status);
        RaiseLocalEvent(ent, ref ev);
        return ev.Status;
    }

    private VgNanoStatus DefaultStatus(Entity<VgNanoUiComponent> ent, EntityUid actor)
    {
        if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(actor))
            return VgNanoStatus.Close;

        var isGhost = HasComp<GhostComponent>(actor);
        if (ent.Comp.IgnoreDistance || isGhost && _admin.IsAdmin(actor))
            return VgNanoStatus.Interactive;

        // Cyborgs work anything they can see within 7 tiles.
        if (HasComp<BorgChassisComponent>(actor) && _examine.InRangeUnOccluded(actor, ent.Owner, 7.5f, e => e == ent.Owner))
            return VgNanoStatus.Interactive;

        if (isGhost)
            return VgNanoStatus.Update;

        var userPos = _transform.GetMapCoordinates(actor);
        var pos = _transform.GetMapCoordinates(ent.Owner);
        if (userPos.MapId != pos.MapId)
            return VgNanoStatus.Close;

        // BYOND's get_dist: the larger of the x and y distances, in whole tiles.
        Vector2i userTile, tile;
        var grid = _transform.GetGrid(ent.Owner);
        if (grid != null && grid == _transform.GetGrid(actor) && TryComp<MapGridComponent>(grid, out var gridComp))
        {
            userTile = _map.TileIndicesFor((grid.Value, gridComp), userPos);
            tile = _map.TileIndicesFor((grid.Value, gridComp), pos);
        }
        else
        {
            userTile = new Vector2i((int) MathF.Floor(userPos.Position.X), (int) MathF.Floor(userPos.Position.Y));
            tile = new Vector2i((int) MathF.Floor(pos.Position.X), (int) MathF.Floor(pos.Position.Y));
        }
        var delta = tile - userTile;
        var dist = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
        if (dist > 4)
            return VgNanoStatus.Close;

        // allowed_user_stat 0: only the conscious can use it.
        // Users that aren't mobs (no mob state) count as conscious.
        if (TryComp<Content.Shared.Mobs.Components.MobStateComponent>(actor, out var mobState) && !_mobState.IsAlive(actor, mobState)
            || HasComp<SleepingComponent>(actor))
            return VgNanoStatus.Disabled;
        if (_cuffable.IsCuffed(actor) || _standing.IsDown(actor))
            return VgNanoStatus.Update;
        // What's on the machine's own tile doesn't block the view of it: the wall a wall-mounted machine is on,
        // an APC next to it.
        if (dist > 0)
        {
            var onTile = new HashSet<EntityUid> { ent.Owner };
            if (grid != null && TryComp<MapGridComponent>(grid, out var g))
            {
                var anchored = _map.GetAnchoredEntitiesEnumerator(grid.Value, g, tile);
                while (anchored.MoveNext(out var a))
                    onTile.Add(a.Value);
            }
            if (!_examine.InRangeUnOccluded(actor, ent.Owner, ViewRange, e => onTile.Contains(e)))
                return VgNanoStatus.Disabled;
        }
        if (dist <= 1)
            return VgNanoStatus.Interactive;
        if (dist <= 2)
            return VgNanoStatus.Update;
        return VgNanoStatus.Disabled;
    }
}
