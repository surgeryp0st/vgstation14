using Content.Server.Power.Components;
using Content.Shared._VG.VGUI;
using Content.Shared.Access.Systems;
using Content.Shared.Disposal.Components;
using Content.Shared.Disposal.Unit;
using Robust.Shared.Timing;

namespace Content.Server._VG.Disposal;

/// <summary>
///     vg13's disposal bin window (disposalsbin.tmpl) on SS14's disposal units: the handle is SS14's engage, the pump
///     its power switch, and a unit with SS14's tagger gets a Tag button for SS14's tagger window.
/// </summary>
public sealed class VgDisposalUiSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DisposalUnitComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<DisposalUnitComponent, VgUiActionEvent>(OnVgUiAction);
    }

    /// <summary>How full the unit's pressure is, 0 to 1, as SS14's own window works it out.</summary>
    private float Pressure(DisposalUnitComponent unit)
    {
        if (unit.DisablePressure)
            return 1;
        var left = (float) (unit.NextPressurized - _timing.CurTime).TotalSeconds;
        return Math.Clamp(1 - left * unit.PressurePerSecond, 0, 1);
    }

    private bool PumpOn(EntityUid uid)
    {
        return !TryComp<ApcPowerReceiverComponent>(uid, out var receiver) || !receiver.PowerDisabled;
    }

    private void OnVgUiData(Entity<DisposalUnitComponent> ent, ref VgUiDataEvent args)
    {
        var pressure = Pressure(ent.Comp);
        // vg13 mode: 0 off, 1 pressurizing, 2 idle and ready.
        var mode = !PumpOn(ent) ? 0 : pressure < 1 ? 1 : 2;
        args.Data = new
        {
            Pressure = MathF.Round(pressure * 100),
            Flush = ent.Comp.Engaged,
            Mode = mode,
            Tagger = HasComp<DisposalTaggerComponent>(ent),
        };
    }

    /// <summary>vg13 Topic(): handle (engage), pump (power) and eject; tag opens SS14's tagger window.</summary>
    private void OnVgUiAction(Entity<DisposalUnitComponent> ent, ref VgUiActionEvent args)
    {
        args.TryGetBool("value", out var on);
        BoundUserInterfaceMessage? message = args.Action switch
        {
            "handle" when on != ent.Comp.Engaged => new DisposalUnitUiButtonPressedMessage(DisposalUnitUiButton.Engage),
            "pump" when on != PumpOn(ent) => new DisposalUnitUiButtonPressedMessage(DisposalUnitUiButton.Power),
            "eject" => new DisposalUnitUiButtonPressedMessage(DisposalUnitUiButton.Eject),
            _ => null,
        };
        // SS14's tagger window, behind the tagger's access as SS14's own button is.
        if (args.Action == "tag" && HasComp<DisposalTaggerComponent>(ent) && _access.IsAllowed(args.Actor, ent))
            _ui.TryToggleUi(ent.Owner, DisposalTaggerUiKey.Key, args.Actor);
        if (message == null)
            return;
        message.Actor = args.Actor;
        RaiseLocalEvent(ent, (object) message);
    }
}
