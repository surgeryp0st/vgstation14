using System.Linq;
using Content.Server.Administration.Managers;
using Content.Shared._VG.VGUI;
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

namespace Content.Server._VG.VGUI;

/// <summary>
/// VGUI on the server (vg13's nanoui/nanomanager): sends each viewer its window's data, then
/// only what changed, keeps vg13's status rules, and passes clicks from interactive users to the
/// machine as <see cref="VgUiActionEvent"/>. See docs/_VG/vgui.md.
/// </summary>
public sealed partial class VgUiSystem : EntitySystem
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

        Subs.BuiEvents<VgUiComponent>(VgUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
            subs.Event<VgUiRequestMessage>(OnRequest);
            subs.Event<VgUiActionMessage>(OnAction);
        });
    }

    /// <summary>Opens the machine's window for a user (vg13's ui_interact with a new nanoui).</summary>
    public bool Open(EntityUid uid, EntityUid actor)
    {
        return _ui.TryOpenUi(uid, VgUiKey.Key, actor);
    }

    /// <summary>
    /// Opens a window with its own template on any entity (a mob's input() boxes, which can't each have a
    /// component), adding the VGUI interface if it has none. Opening another replaces this user's open one.
    /// </summary>
    public bool Open(EntityUid uid, EntityUid actor, VgUiWindowSpec spec)
    {
        var comp = EnsureComp<VgUiComponent>(uid);
        if (!_ui.HasUi(uid, VgUiKey.Key))
            _ui.SetUi(uid, VgUiKey.Key, new InterfaceData("VgUiBoundUserInterface", 4.5f, false));

        if (comp.Viewers.TryGetValue(actor, out var viewer))
        {
            viewer.Spec = spec;
            viewer.Data = null;
            Refresh((uid, comp), actor, viewer);
            return true;
        }

        comp.Pending[actor] = spec;
        return _ui.TryOpenUi(uid, VgUiKey.Key, actor);
    }

    /// <summary>Closes this user's window on the entity.</summary>
    public void Close(EntityUid uid, EntityUid actor)
    {
        _ui.CloseUi(uid, VgUiKey.Key, actor);
    }

    /// <summary>Sends every open window of this machine its data now (vg13's nanomanager.update_uis).</summary>
    public void Update(EntityUid uid, VgUiComponent? comp = null)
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
        var query = EntityQueryEnumerator<VgUiComponent>();
        var due = new List<(EntityUid, VgUiComponent, EntityUid, VgUiViewer)>();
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

    private void OnOpened(Entity<VgUiComponent> ent, ref BoundUIOpenedEvent args)
    {
        // Send the data at once: the client opens its window when the click is predicted, before the server
        // knows the viewer, so its VgUiRequestMessage can arrive too early and be dropped. The request still
        // gets a full resend for a window that opens after this message arrives.
        var viewer = new VgUiViewer { Spec = ent.Comp.Pending.Remove(args.Actor, out var spec) ? spec : null };
        ent.Comp.Viewers[args.Actor] = viewer;
        Refresh(ent, args.Actor, viewer);
    }

    private void OnClosed(Entity<VgUiComponent> ent, ref BoundUIClosedEvent args)
    {
        ent.Comp.Viewers.Remove(args.Actor);
        ent.Comp.Pending.Remove(args.Actor);
    }

    private void OnRequest(Entity<VgUiComponent> ent, ref VgUiRequestMessage args)
    {
        if (!ent.Comp.Viewers.TryGetValue(args.Actor, out var viewer))
            return;

        viewer.Data = null;
        Refresh(ent, args.Actor, viewer);
    }

    private void OnAction(Entity<VgUiComponent> ent, ref VgUiActionMessage args)
    {
        if (!ent.Comp.Viewers.TryGetValue(args.Actor, out var viewer))
            return;

        // As vg13's nanoui Topic(): re-check the status, and only interactive users get through.
        if (GetStatus(ent, args.Actor) != VgUiStatus.Interactive)
        {
            Refresh(ent, args.Actor, viewer);
            return;
        }

        var ev = new VgUiActionEvent(args.Actor, args.Action, args.Args) { Template = TemplateOf(ent.Comp, viewer) };
        RaiseLocalEvent(ent, ref ev);

        if (!ev.NoUpdate && !TerminatingOrDeleted(ent))
            Update(ent, ent.Comp);
    }

    private void Refresh(Entity<VgUiComponent> ent, EntityUid actor, VgUiViewer viewer)
    {
        var status = GetStatus(ent, actor);
        if (status == VgUiStatus.Close)
        {
            _ui.CloseUi(ent.Owner, VgUiKey.Key, actor);
            return;
        }

        viewer.NextUpdate = _timing.CurTime + ent.Comp.UpdateInterval;

        var spec = viewer.Spec;
        var title = spec?.Title ?? ent.Comp.Title;
        var msg = new VgUiUpdateMessage
        {
            Template = TemplateOf(ent.Comp, viewer),
            Title = string.IsNullOrEmpty(title) ? Name(ent) : title,
            Width = spec is { Width: > 0 } ? spec.Width : ent.Comp.Width,
            Height = spec is { Height: > 0 } ? spec.Height : ent.Comp.Height,
            Status = status,
            User = Name(actor),
        };

        // A disabled window gets no new data (vg13: no updates while red), except its first.
        if (status == VgUiStatus.Disabled && viewer.Data != null)
        {
            if (viewer.Status == status)
                return;
            viewer.Status = status;
            _ui.ServerSendUiMessage(ent.Owner, VgUiKey.Key, msg, actor);
            return;
        }

        var data = GetData(ent, actor, msg.Template);
        if (viewer.Data == null)
        {
            msg.Full = data;
        }
        else
        {
            var patches = VgUiDiff.Diff(viewer.Data, data);
            if (patches.Count == 0 && viewer.Status == status)
                return;
            msg.Patches = patches;
        }

        viewer.Data = data;
        viewer.Status = status;
        _ui.ServerSendUiMessage(ent.Owner, VgUiKey.Key, msg, actor);
    }

    private static string TemplateOf(VgUiComponent comp, VgUiViewer viewer)
    {
        return viewer.Spec?.Template ?? comp.Template;
    }

    /// <summary>The window's data for this user, from the machine's <see cref="VgUiDataEvent"/> handler.</summary>
    public VgUiValue GetData(EntityUid uid, EntityUid actor, string? template = null)
    {
        var ev = new VgUiDataEvent(actor) { Template = template ?? CompOrNull<VgUiComponent>(uid)?.Template ?? string.Empty };
        RaiseLocalEvent(uid, ref ev);
        var value = VgUiConvert.From(ev.Data, EntityManager);
        return value.Kind == VgUiKind.Map
            ? value
            : VgUiValue.Map(new Dictionary<string, VgUiValue> { ["value"] = value });
    }

    /// <summary>vg13's nanoui_default_status_proc, then <see cref="VgUiStatusEvent"/>.</summary>
    public VgUiStatus GetStatus(Entity<VgUiComponent> ent, EntityUid actor)
    {
        var status = DefaultStatus(ent, actor);
        var ev = new VgUiStatusEvent(actor, status);
        RaiseLocalEvent(ent, ref ev);
        return ev.Status;
    }

    private VgUiStatus DefaultStatus(Entity<VgUiComponent> ent, EntityUid actor)
    {
        if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(actor))
            return VgUiStatus.Close;

        var isGhost = HasComp<GhostComponent>(actor);
        if (ent.Comp.IgnoreDistance || isGhost && _admin.IsAdmin(actor))
            return VgUiStatus.Interactive;

        // Cyborgs work anything they can see within 7 tiles.
        if (HasComp<BorgChassisComponent>(actor) && _examine.InRangeUnOccluded(actor, ent.Owner, 7.5f, e => e == ent.Owner))
            return VgUiStatus.Interactive;

        if (isGhost)
            return VgUiStatus.Update;

        var userPos = _transform.GetMapCoordinates(actor);
        var pos = _transform.GetMapCoordinates(ent.Owner);
        if (userPos.MapId != pos.MapId)
            return VgUiStatus.Close;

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
            return VgUiStatus.Close;

        // allowed_user_stat 0: only the conscious can use it.
        // Users that aren't mobs (no mob state) count as conscious.
        if (TryComp<Content.Shared.Mobs.Components.MobStateComponent>(actor, out var mobState) && !_mobState.IsAlive(actor, mobState)
            || HasComp<SleepingComponent>(actor))
            return VgUiStatus.Disabled;
        if (_cuffable.IsCuffed(actor) || _standing.IsDown(actor))
            return VgUiStatus.Update;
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
                return VgUiStatus.Disabled;
        }
        if (dist <= 1)
            return VgUiStatus.Interactive;
        if (dist <= 2)
            return VgUiStatus.Update;
        return VgUiStatus.Disabled;
    }
}
