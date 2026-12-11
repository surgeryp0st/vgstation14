using Content.Server._VG.VGUI;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._VG.VGUI;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.NodeContainer;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13's canister window (canister.tmpl) on SS14's gas canisters: the data from SS14's canister, and its clicks
///     turned into SS14's own canister messages.
/// </summary>
public sealed class VgCanisterUiSystem : EntitySystem
{
    [Dependency] private NodeContainerSystem _nodeContainer = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GasCanisterComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<GasCanisterComponent, VgUiActionEvent>(OnVgUiAction);
    }

    private void OnVgUiData(Entity<GasCanisterComponent> ent, ref VgUiDataEvent args)
    {
        var canister = ent.Comp;
        var portConnected = TryComp<NodeContainerComponent>(ent, out var nodes)
                            && _nodeContainer.TryGetNode(nodes, canister.PortName, out PipeNode? port)
                            && port.NodeGroup?.Nodes.Count > 1;

        var data = new Dictionary<string, object?>
        {
            ["name"] = Name(ent),
            // vg13 relabels to another canister colour; SS14's canisters are fixed kinds.
            ["canLabel"] = false,
            ["portConnected"] = portConnected,
            ["tankPressure"] = MathF.Round(MathF.Max(0, canister.Air.Pressure)),
            ["releasePressure"] = MathF.Round(canister.ReleasePressure),
            ["minReleasePressure"] = MathF.Round(canister.MinReleasePressure),
            ["maxReleasePressure"] = MathF.Round(canister.MaxReleasePressure),
            ["valveOpen"] = canister.ReleaseValveOpen,
            ["hasHoldingTank"] = canister.GasTankSlot.Item != null,
        };
        if (canister.GasTankSlot.Item is { } tank && TryComp<GasTankComponent>(tank, out var gasTank))
        {
            data["holdingTank"] = new Dictionary<string, object>
            {
                ["name"] = Name(tank),
                ["tankPressure"] = MathF.Round(MathF.Max(0, gasTank.Air.Pressure)),
            };
        }
        args.Data = data;
    }

    /// <summary>vg13 Topic(): toggle, remove_tank and pressure_adj, as SS14's canister messages.</summary>
    private void OnVgUiAction(Entity<GasCanisterComponent> ent, ref VgUiActionEvent args)
    {
        BoundUserInterfaceMessage? message = args.Action switch
        {
            "toggle" => new GasCanisterChangeReleaseValveMessage(!ent.Comp.ReleaseValveOpen),
            "remove_tank" => new GasCanisterHoldingTankEjectMessage(),
            "pressure_adj" when args.TryGetFloat("value", out var diff) =>
                new GasCanisterChangeReleasePressureMessage(ent.Comp.ReleasePressure + diff),
            _ => null,
        };
        if (message == null)
            return;
        message.Actor = args.Actor;
        RaiseLocalEvent(ent, (object) message);
    }
}
