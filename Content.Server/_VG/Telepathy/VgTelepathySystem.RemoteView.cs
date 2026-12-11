using Content.Server.Speech;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Life;
using Content.Shared._VG.Popups;
using Content.Server._VG.VGUI;
using Content.Shared._VG.Telepathy;
using Content.Shared._VG.VGUI;
using Content.Shared.Bed.Sleep;
using Content.Shared.Speech.Components;
using Robust.Shared.Player;
using Robust.Server.GameObjects;
using Content.Shared.Speech;

namespace Content.Server._VG.Telepathy;

/// <summary>
///     vg13 remote viewing: pick someone you've heard, and your eyes are theirs until you pick yourself, fall
///     unconscious, or lose the gene.
/// </summary>
public sealed partial class VgTelepathySystem
{
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private ViewSubscriberSystem _viewSubscriber = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private void InitializeRemoteView()
    {
        SubscribeLocalEvent<VgRemoteViewComponent, ComponentStartup>(OnRemoteStartup);
        SubscribeLocalEvent<VgRemoteViewComponent, ComponentShutdown>(OnRemoteShutdown);
        SubscribeLocalEvent<VgRemoteViewComponent, ListenEvent>(OnRemoteListen);
        SubscribeLocalEvent<VgRemoteViewComponent, VgLifeTickEvent>(OnRemoteLife);
        SubscribeLocalEvent<VgRemoteViewComponent, VgRemoteViewSelectMessage>(OnRemoteSelect);
        SubscribeLocalEvent<VgRemoteViewComponent, VgUiDataEvent>(OnRemoteViewUiData);
        SubscribeLocalEvent<VgRemoteViewComponent, VgUiActionEvent>(OnRemoteViewUiAction);
        SubscribeLocalEvent<VgDnaComponent, VgRemoteViewActionEvent>(OnRemoteAction);
    }

    private void OnRemoteStartup(Entity<VgRemoteViewComponent> ent, ref ComponentStartup args) => SetUpRemote(ent);

    private void SetUpRemote(EntityUid uid)
    {
        EnsureComp<ActiveListenerComponent>(uid);
    }

    private void OnRemoteShutdown(Entity<VgRemoteViewComponent> ent, ref ComponentShutdown args)
    {
        StopViewing(ent);
        _vgui.Close(ent.Owner, ent.Owner);
    }

    private void OnRemoteListen(Entity<VgRemoteViewComponent> ent, ref ListenEvent args)
    {
        if (_mobState.IsAlive(ent) && !HasComp<SleepingComponent>(ent))
            Heard(ent, ent.Comp.HeardBefore, args.Source);
    }

    /// <summary>vg13 remoteobserve choose_targets(): the list of voices heard before.</summary>
    private void OnRemoteAction(Entity<VgDnaComponent> ent, ref VgRemoteViewActionEvent args)
    {
        if (args.Handled || !TryComp<VgRemoteViewComponent>(ent, out var remote))
            return;

        args.Handled = true;
        _vgui.Open(ent, ent, new VgUiWindowSpec(RemoteViewTemplate, Loc.GetString("vg-remote-view-title"), 300, 260));
    }

    public const string RemoteViewTemplate = "remote_view";

    private void OnRemoteViewUiData(Entity<VgRemoteViewComponent> ent, ref VgUiDataEvent args)
    {
        if (args.Template != RemoteViewTemplate)
            return;

        var names = new List<string>();
        foreach (var (name, target) in ent.Comp.HeardBefore)
        {
            if (!Deleted(target))
                names.Add(name);
        }

        names.Sort();
        args.Data = new { Names = names };
    }

    /// <summary>A name from the list, or none (your own eyes again).</summary>
    private void OnRemoteViewUiAction(Entity<VgRemoteViewComponent> ent, ref VgUiActionEvent args)
    {
        if (args.Template != RemoteViewTemplate || args.Action != "select" || !args.TryGetString("target", out var target))
            return;
        args.NoUpdate = true;
        var select = new VgRemoteViewSelectMessage(target.Length > 0 ? target : null) { Actor = args.Actor };
        OnRemoteSelect(ent, ref select);
    }

    /// <summary>vg13 remoteobserve cast(): reset_view(target), unless their mind can't be reached.</summary>
    private void OnRemoteSelect(Entity<VgRemoteViewComponent> ent, ref VgRemoteViewSelectMessage args)
    {
        _vgui.Close(ent.Owner, ent.Owner);
        StopViewing(ent);

        if (args.Target == null || !ent.Comp.HeardBefore.TryGetValue(args.Target, out var target) || Deleted(target))
            return;

        if (!_mobState.IsAlive(ent))
            return;

        // vg13 can_mind_interact(): not the psy-resistant, the dead or the mindless.
        if (VgMutations.Has(EntityManager, target, VgMutations.PsyResist) || !_mobState.IsAlive(target) ||
            !TryComp<Content.Shared.Mind.Components.MindContainerComponent>(target, out var mind) || !mind.HasMind)
        {
            _vgPopup.Self(ent, Loc.GetString("vg-remote-view-cant", ("target", target)), null);
            return;
        }

        StartViewing(ent, target);
    }

    public void StartViewing(Entity<VgRemoteViewComponent> ent, EntityUid target)
    {
        StopViewing(ent);
        ent.Comp.Viewing = target;
        _eye.SetTarget(ent, target);
        if (TryComp<ActorComponent>(ent, out var actor))
            _viewSubscriber.AddViewSubscriber(target, actor.PlayerSession);
    }

    public void StopViewing(Entity<VgRemoteViewComponent> ent)
    {
        if (ent.Comp.Viewing is not { } target)
            return;

        ent.Comp.Viewing = null;
        if (!TerminatingOrDeleted(ent))
            _eye.SetTarget(ent, null);
        if (TryComp<ActorComponent>(ent, out var actor) && !TerminatingOrDeleted(target))
            _viewSubscriber.RemoveViewSubscriber(target, actor.PlayerSession);
    }

    /// <summary>vg13 human Life(): an unconscious viewer, or one whose target is gone, sees through their own eyes again.</summary>
    private void OnRemoteLife(Entity<VgRemoteViewComponent> ent, ref VgLifeTickEvent args)
    {
        if (ent.Comp.Viewing is not { } target)
            return;

        if (!_mobState.IsAlive(ent) || HasComp<SleepingComponent>(ent) || TerminatingOrDeleted(target) || !_mobState.IsAlive(target))
            StopViewing(ent);
    }
}
