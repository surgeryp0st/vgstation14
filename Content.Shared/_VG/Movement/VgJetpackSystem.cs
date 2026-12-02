using Content.Shared._VG.Popups;
using Content.Shared.Actions;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 jetpacks (code/game/objects/items/weapons/tanks/jetpack.dm, human Process_Spacemove()) on SS14's: a jetpack
///     that's on lets a vg13 mob step through space when it's worn on the back or in suit storage and the mob isn't
///     lying down, each step burning 0.01 mol of its gas (allow_thrust(0.01); out of gas, it switches off). It only
///     stops a drift with stabilisation switched on (off by default; vg13's "Toggle Jetpack Stabilization", only while
///     the jetpack is on), and that costs gas too. SS14's gas use over time doesn't apply to vg13 mobs.
/// </summary>
public sealed class VgJetpackSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgTileMovementSystem _tile = default!;

    /// <summary>
    ///     vg13 allow_thrust(0.01): the gas a thrust takes.
    /// </summary>
    public const float ThrustMoles = 0.01f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgJetpackComponent, GetItemActionsEvent>(OnGetActions);
        SubscribeLocalEvent<VgJetpackComponent, VgToggleJetpackStabilizationEvent>(OnToggleStabilization);
    }

    private void OnGetActions(Entity<VgJetpackComponent> ent, ref GetItemActionsEvent args)
    {
        args.AddAction(ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    /// <summary>
    ///     vg13 toggle_rockets(), available only while the jetpack is on.
    /// </summary>
    private void OnToggleStabilization(Entity<VgJetpackComponent> ent, ref VgToggleJetpackStabilizationEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (!HasComp<ActiveJetpackComponent>(ent))
        {
            _popup.Self(args.Performer, Loc.GetString("vg-jetpack-not-on"), args.Performer);
            return;
        }

        ent.Comp.Stabilization = !ent.Comp.Stabilization;
        Dirty(ent);
        if (ent.Comp.ActionEntity is { } action)
            _actions.SetToggled(action, ent.Comp.Stabilization);
        _popup.Self(args.Performer,
            Loc.GetString(ent.Comp.Stabilization ? "vg-jetpack-stabilization-on" : "vg-jetpack-stabilization-off"),
            args.Performer);
    }

    /// <summary>
    ///     vg13 human Process_Spacemove()'s jetpack check: a jetpack that's on, on the back or in suit storage, while not
    ///     lying down; when stopping a drift (<paramref name="checkDrift"/>), only with stabilisation on. Burns the gas of
    ///     a thrust. Server only.
    /// </summary>
    public bool Thrusts(EntityUid user, bool checkDrift)
    {
        if (!TryComp<JetpackUserComponent>(user, out var jetUser) || !TryComp<VgJetpackComponent>(jetUser.Jetpack, out var jetpack))
            return false;

        if (!_inventory.TryGetContainingSlot(jetUser.Jetpack, out var slot) || slot.Name is not ("back" or "suitstorage"))
            return false;

        if (checkDrift && !jetpack.Stabilization || _tile.LyingDown(user))
            return false;

        if (_net.IsClient)
            return true;

        var ev = new VgJetpackThrustEvent(ThrustMoles);
        RaiseLocalEvent(jetUser.Jetpack, ref ev);
        return ev.Allowed;
    }
}

/// <summary>
///     vg13's jetpack additions on an SS14 jetpack: the stabilisation switch.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgJetpackComponent : Component
{
    /// <summary>
    ///     vg13 stabilization_on: whether the jetpack stops you drifting.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Stabilization;

    [DataField]
    public EntProtoId Action = "ActionVgToggleJetpackStabilization";

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;
}

public sealed partial class VgToggleJetpackStabilizationEvent : InstantActionEvent;

/// <summary>
///     Raised on a jetpack for a thrust (vg13 allow_thrust()); the server takes the gas and says whether there was
///     enough.
/// </summary>
[ByRefEvent]
public record struct VgJetpackThrustEvent(float Moles, bool Allowed = false);
