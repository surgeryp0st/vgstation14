using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Genetics;

/// <summary>
///     vg13 telekinesis (_onclick/telekinesis.dm): with M_TK, an empty-handed click on something out of reach uses it as
///     if by hand (anchored things) or takes hold of it with "The Force" (loose objects). Clicking with The Force throws
///     what it holds at what you clicked, or uses it on something next to it. Server-side, as vg13's clicks are here.
/// </summary>
public sealed class VgTelekinesisSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    /// <summary>vg13 tk_maxrange.</summary>
    public const float MaxRange = 15;

    private static readonly EntProtoId GrabProto = "VgTkGrab";
    private static readonly TimeSpan ThrowDelay = TimeSpan.FromSeconds(0.3);
    private static readonly TimeSpan ClickDelay = TimeSpan.FromSeconds(0.8);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTkGrabComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgTkGrabComponent, GotUnequippedHandEvent>(OnUnequipped);
    }

    /// <summary>
    ///     vg13 RangedAttack() with M_TK, from the <c>// VG</c> hook for empty-handed clicks out of reach. Returns whether
    ///     telekinesis did something.
    /// </summary>
    public bool TryTelekinesis(EntityUid user, EntityUid target)
    {
        if (_net.IsClient || !VgMutations.Has(EntityManager, user, VgMutations.Tk) || HasComp<MobStateComponent>(target))
            return false;

        if (!InRange(user, target))
            return false;

        var xform = Transform(target);
        if (xform.Anchored)
        {
            // vg13 atom/attack_tk(): as if by hand.
            _interaction.InteractHand(user, target);
            return true;
        }

        if (xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid)
            return false;

        var grab = Spawn(GrabProto, Transform(user).Coordinates);
        if (!_hands.TryPickup(user, grab, checkActionBlocker: false, animate: false))
        {
            Del(grab);
            _popup.Self(user, Loc.GetString("vg-tk-wave-hands"), null);
            return true;
        }

        var comp = Comp<VgTkGrabComponent>(grab);
        comp.Host = user;
        comp.Focus = target;
        Dirty(grab, comp);
        return true;
    }

    private bool InRange(EntityUid user, EntityUid target)
    {
        var a = _transform.GetMapCoordinates(user);
        var b = _transform.GetMapCoordinates(target);
        return a.MapId == b.MapId && (a.Position - b.Position).Length() <= MaxRange;
    }

    /// <summary>vg13 tk_grab afterattack().</summary>
    private void OnAfterInteract(Entity<VgTkGrabComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        var user = args.User;
        _combat.DelayNextAttack(user, ClickDelay);
        if (_timing.CurTime < ent.Comp.LastThrow + ThrowDelay)
            return;

        if (ent.Comp.Host != user || !VgMutations.Has(EntityManager, user, VgMutations.Tk))
        {
            QueueDel(ent);
            return;
        }

        if (ent.Comp.Focus is not { } focus || TerminatingOrDeleted(focus))
        {
            QueueDel(ent);
            return;
        }

        var where = args.Target is { } t ? Transform(t).Coordinates : args.ClickLocation;
        var mapWhere = _transform.ToMapCoordinates(where);
        var userMap = _transform.GetMapCoordinates(user);
        var focusMap = _transform.GetMapCoordinates(focus);
        if (mapWhere.MapId != userMap.MapId ||
            Math.Max((mapWhere.Position - userMap.Position).Length(), (focusMap.Position - userMap.Position).Length()) > MaxRange)
        {
            _popup.Self(user, Loc.GetString("vg-tk-too-far"), null);
            return;
        }

        // Clicking what you hold does nothing here (vg13 attack_self_tk() is empty for most things).
        if (args.Target == focus)
            return;

        // An item used on something next to it, as if in your hand.
        if (args.Target is { } target && (focusMap.Position - mapWhere.Position).Length() <= 1.5f)
        {
            _interaction.InteractUsing(user, focus, target, where, checkCanInteract: false, checkCanUse: false);
            return;
        }

        // Otherwise it's thrown at what you clicked.
        ent.Comp.LastThrow = _timing.CurTime;
        _throwing.TryThrow(focus, where, 10f, user);
    }

    /// <summary>vg13 tk_grab dropped(): The Force is gone once it leaves your hand.</summary>
    private void OnUnequipped(Entity<VgTkGrabComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (_net.IsServer)
            QueueDel(ent);
    }
}

/// <summary>vg13 /obj/item/tk_grab: "The Force", holding <see cref="Focus"/> from afar.</summary>
[RegisterComponent, Robust.Shared.GameStates.NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgTkGrabComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Focus;

    [DataField, AutoNetworkedField]
    public EntityUid? Host;

    [ViewVariables]
    public TimeSpan LastThrow;
}
