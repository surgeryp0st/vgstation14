using Content.Server.VendingMachines;
using Content.Server.VendingMachines.Components;
using Content.Server.Wires;
using Content.Shared._VG.Vending;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.VendingMachines.Components;
using Content.Shared.Wires;

namespace Content.Server._VG.Vending;

// vg13's four vending wires (code/datums/wires/vending.dm) in SS14's wire window: Firing, Contraband, Shock and
// ID Scan, with vg13's cut, mend and pulse effects. The lights follow vg13's: orange shock, red firing, green
// contraband, and the ID scan light.

/// <summary>Firing: cut makes the machine throw its stock at people, pulse toggles it.</summary>
[DataDefinition]
public sealed partial class VgVendingFiringWireAction : ComponentWireAction<VendingMachineComponent>
{
    public override Color Color { get; set; } = Color.Red;
    public override string Name { get; set; } = "wire-name-vg-vending-firing";
    public override object StatusKey => VgVendingWireKey.Firing;

    // vg13: "The red light is blinking" until it's firing, then off.
    public override StatusLightState? GetLightState(Wire wire, VendingMachineComponent comp) =>
        EntityManager.HasComponent<VendingMachineShootComponent>(wire.Owner) ? StatusLightState.Off : StatusLightState.BlinkingSlow;

    public override bool Cut(EntityUid user, Wire wire, VendingMachineComponent comp)
    {
        EntityManager.System<VendingMachineSystem>().SetShooting(wire.Owner, true);
        return true;
    }

    public override bool Mend(EntityUid user, Wire wire, VendingMachineComponent comp)
    {
        EntityManager.System<VendingMachineSystem>().SetShooting(wire.Owner, false);
        return true;
    }

    public override void Pulse(EntityUid user, Wire wire, VendingMachineComponent comp)
    {
        var shooting = EntityManager.HasComponent<VendingMachineShootComponent>(wire.Owner);
        EntityManager.System<VendingMachineSystem>().SetShooting(wire.Owner, !shooting);
    }
}

/// <summary>Contraband: pulse toggles the hidden stock, cut hides it, mend does nothing.</summary>
[DataDefinition]
public sealed partial class VgVendingContrabandWireAction : ComponentWireAction<VendingMachineComponent>
{
    public override Color Color { get; set; } = Color.Green;
    public override string Name { get; set; } = "wire-name-vg-vending-contraband";
    public override object StatusKey => VgVendingWireKey.Contraband;

    public override StatusLightState? GetLightState(Wire wire, VendingMachineComponent comp) =>
        comp.Contraband ? StatusLightState.On : StatusLightState.Off;

    public override bool Cut(EntityUid user, Wire wire, VendingMachineComponent comp)
    {
        EntityManager.System<VendingMachineSystem>().SetContraband((wire.Owner, comp), false);
        return true;
    }

    public override bool Mend(EntityUid user, Wire wire, VendingMachineComponent comp) => true;

    public override void Pulse(EntityUid user, Wire wire, VendingMachineComponent comp)
    {
        EntityManager.System<VendingMachineSystem>().SetContraband((wire.Owner, comp), !comp.Contraband);
    }
}

/// <summary>Shock: pulse electrifies for 30 seconds, cut for good, mend turns it off.</summary>
[DataDefinition]
public sealed partial class VgVendingShockWireAction : ComponentWireAction<VgVendingComponent>
{
    public override Color Color { get; set; } = Color.Orange;
    public override string Name { get; set; } = "wire-name-vg-vending-shock";
    public override object StatusKey => VgVendingWireKey.Shock;

    public override StatusLightState? GetLightState(Wire wire, VgVendingComponent comp) =>
        EntityManager.System<VgVendingSystem>().IsElectrified(wire.Owner) ? StatusLightState.On : StatusLightState.Off;

    public override bool Cut(EntityUid user, Wire wire, VgVendingComponent comp)
    {
        EntityManager.System<VgVendingSystem>().Electrify((wire.Owner, comp), null);
        return true;
    }

    public override bool Mend(EntityUid user, Wire wire, VgVendingComponent comp)
    {
        EntityManager.System<VgVendingSystem>().Unelectrify((wire.Owner, comp));
        return true;
    }

    public override void Pulse(EntityUid user, Wire wire, VgVendingComponent comp)
    {
        EntityManager.System<VgVendingSystem>().Electrify((wire.Owner, comp), TimeSpan.FromSeconds(30));
    }
}

/// <summary>ID Scan: pulse toggles the access check, cut turns it on for good (vg13's scan_id = 1).</summary>
[DataDefinition]
public sealed partial class VgVendingIdScanWireAction : ComponentWireAction<VendingMachineComponent>
{
    public override Color Color { get; set; } = Color.Purple;
    public override string Name { get; set; } = "wire-name-vg-vending-idscan";
    public override object StatusKey => VgVendingWireKey.IdScan;

    // vg13: a purple light while scanning IDs, yellow when not; here on and off.
    public override StatusLightState? GetLightState(Wire wire, VendingMachineComponent comp) =>
        !EntityManager.TryGetComponent<AccessReaderComponent>(wire.Owner, out var reader) || reader.Enabled
            ? StatusLightState.On
            : StatusLightState.Off;

    public override bool Cut(EntityUid user, Wire wire, VendingMachineComponent comp)
    {
        if (EntityManager.TryGetComponent<AccessReaderComponent>(wire.Owner, out var reader))
            EntityManager.System<AccessReaderSystem>().SetActive((wire.Owner, reader), true);
        return true;
    }

    public override bool Mend(EntityUid user, Wire wire, VendingMachineComponent comp) => true;

    public override void Pulse(EntityUid user, Wire wire, VendingMachineComponent comp)
    {
        if (EntityManager.TryGetComponent<AccessReaderComponent>(wire.Owner, out var reader))
            EntityManager.System<AccessReaderSystem>().SetActive((wire.Owner, reader), !reader.Enabled);
    }
}
