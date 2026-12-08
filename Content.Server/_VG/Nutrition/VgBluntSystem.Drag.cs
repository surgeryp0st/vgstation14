using Content.Server.Chat.Systems;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.Interaction.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared.Smoking;
using Robust.Shared.Random;

namespace Content.Server._VG.Nutrition;

/// <summary>
///     vg13 cigarette attack_self(): using a lit smoke in hand takes a drag (a 2 s do_after during which it smokes as if
///     in your mouth), or, on disarm or harm intent, drops it and treads it out.
/// </summary>
public sealed partial class VgBluntSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 do_after(user, src, 2 SECONDS).</summary>
    private static readonly TimeSpan DragTime = TimeSpan.FromSeconds(2);

    private static readonly LocId[] DragMessages =
    [
        "vg-smoke-drag-inhales",
        "vg-smoke-drag-takes",
        "vg-smoke-drag-draws",
    ];

    private void InitializeDrag()
    {
        SubscribeLocalEvent<VgSmokeTimeComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgSmokeTimeComponent, VgSmokeDragDoAfterEvent>(OnDragDoAfter);
    }

    private void OnUseInHand(Entity<VgSmokeTimeComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<SmokableComponent>(ent, out var smokable))
            return;

        if (ent.Comp.Pipe)
        {
            args.Handled = UsePipe((ent, ent.Comp, smokable), args.User);
            return;
        }

        if (smokable.State != SmokableState.Lit)
            return;

        var user = args.User;
        if (_combat.GetIntent(user) is VgIntent.Disarm or VgIntent.Harm)
        {
            args.Handled = true;
            TreadOut(ent, user);
            return;
        }

        // vg13: not while something is on your face, and one drag at a time.
        if (ent.Comp.Dragger != null || _inventory.TryGetSlotEntity(user, "mask", out _))
            return;

        var doAfter = new DoAfterArgs(EntityManager, user, DragTime, new VgSmokeDragDoAfterEvent(), ent, used: ent)
        {
            BreakOnMove = true,
            NeedHand = true,
            BreakOnHandChange = true,
        };
        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        args.Handled = true;
        ent.Comp.Dragger = user;
        ent.Comp.DragGiven = false;
        _chat.TrySendInGameICMessage(user, Loc.GetString(_random.Pick(DragMessages), ("item", ent.Owner)),
            InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
    }

    private void OnDragDoAfter(Entity<VgSmokeTimeComponent> ent, ref VgSmokeDragDoAfterEvent args)
    {
        var user = ent.Comp.Dragger;
        var given = ent.Comp.DragGiven;
        ent.Comp.Dragger = null;
        ent.Comp.DragGiven = false;
        if (args.Cancelled || args.Handled || user != args.User)
            return;
        args.Handled = true;

        // vg13's drag spans one process() tick; if this one didn't land inside it, the drag still gives its unit.
        if (given || _inventory.TryGetSlotEntity(user.Value, "mask", out _)
            || !TryComp<SmokableComponent>(ent, out var smokable) || smokable.State != SmokableState.Lit
            || !_solutions.TryGetSolution(ent.Owner, smokable.Solution, out var soln, out var solution) || solution.Volume <= 0)
            return;

        Inhale(soln.Value, user.Value);
    }

    /// <summary>vg13 /pipe/attack_self(): a lit pipe is put out; a smoked one is refilled ("Later meaning never").</summary>
    private bool UsePipe(Entity<VgSmokeTimeComponent, SmokableComponent> ent, EntityUid user)
    {
        var item = ("item", ent.Owner);
        if (ent.Comp2.State == SmokableState.Lit)
        {
            _smoking.SetSmokableState(ent, SmokableState.Unlit, ent.Comp2);
            _vgPopup.Visible(user, Loc.GetString("vg-pipe-put-out-others", ("user", user), item),
                Loc.GetString("vg-pipe-put-out-self", item), null);
            return true;
        }

        if (ent.Comp1.Time >= ent.Comp1.MaxTime)
            return false;

        ent.Comp1.Time = ent.Comp1.MaxTime;
        _vgPopup.Visible(user, Loc.GetString("vg-pipe-refill-others", ("user", user), item),
            Loc.GetString("vg-pipe-refill-self", item), null);
        return true;
    }

    /// <summary>vg13: "[user] calmly drops and treads on the [name], putting it out."</summary>
    private void TreadOut(Entity<VgSmokeTimeComponent> ent, EntityUid user)
    {
        var message = Loc.GetString("vg-smoke-tread-out", ("user", user), ("item", ent.Owner));
        _vgPopup.Visible(user, message, message, null);
        if (ent.Comp.Butt is { } butt)
            Spawn(butt, _transform.GetMapCoordinates(user));
        QueueDel(ent);
    }
}
