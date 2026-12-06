using Content.Shared.Doors;

namespace Content.Shared._VG.Doors;

/// <summary>
///     The parts of vg13's airlock wires that decide whether the door may move, shared so a predicted click agrees
///     with the server.
/// </summary>
public abstract class SharedVgAirlockSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAirlockComponent, BeforeDoorOpenedEvent>(OnBeforeOpened);
        SubscribeLocalEvent<VgAirlockComponent, BeforeDoorClosedEvent>(OnBeforeClosed);
        SubscribeLocalEvent<VgAirlockComponent, BeforeDoorAutoCloseEvent>(OnBeforeAutoClose);
    }

    // vg13 autoclose(): only while autoclose is set, which a cut Speed wire clears.
    private void OnBeforeAutoClose(EntityUid uid, VgAirlockComponent comp, BeforeDoorAutoCloseEvent args)
    {
        if (comp.AutoCloseCut)
            args.Cancel();
    }

    // vg13 open(): if(!forced) ... isWireCut(AIRLOCK_WIRE_OPEN_DOOR). Prying skips this event, as forced.
    private void OnBeforeOpened(EntityUid uid, VgAirlockComponent comp, BeforeDoorOpenedEvent args)
    {
        if (comp.OpenWireCut)
            args.Cancel();
    }

    // vg13 close(): if(!forced) ... isWireCut(AIRLOCK_WIRE_DOOR_BOLTS).
    private void OnBeforeClosed(EntityUid uid, VgAirlockComponent comp, BeforeDoorClosedEvent args)
    {
        if (comp.BoltWireCut && !args.Partial)
            args.Cancel();
    }
}
