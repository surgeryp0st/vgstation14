using System.Linq;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared._VG.NanoUI;
using Content.Shared.Atmos;
using Content.Shared.Interaction;

namespace Content.Server._VG.Atmos.Pipes;

// vg13's device windows: binary/pump and volume_pump interact(), trinary/filter and mixer attack_hand(); the passive
// gate's attack_hand() toggles it.
public sealed partial class VgAtmosDeviceSystem
{
    private void InitializeUi()
    {
        SubscribeLocalEvent<VgGasPumpComponent, ActivateInWorldEvent>(OpenUi);
        SubscribeLocalEvent<VgVolumePumpComponent, ActivateInWorldEvent>(OpenUi);
        SubscribeLocalEvent<VgGasFilterComponent, ActivateInWorldEvent>(OpenUi);
        SubscribeLocalEvent<VgGasMixerComponent, ActivateInWorldEvent>(OpenUi);
        SubscribeLocalEvent<VgPassiveGateComponent, ActivateInWorldEvent>(OnGateActivate);

        SubscribeLocalEvent<VgGasPumpComponent, VgNanoDataEvent>(OnPumpData);
        SubscribeLocalEvent<VgGasPumpComponent, VgNanoActionEvent>(OnPumpAction);
        SubscribeLocalEvent<VgVolumePumpComponent, VgNanoDataEvent>(OnVolumePumpData);
        SubscribeLocalEvent<VgVolumePumpComponent, VgNanoActionEvent>(OnVolumePumpAction);
        SubscribeLocalEvent<VgGasFilterComponent, VgNanoDataEvent>(OnFilterData);
        SubscribeLocalEvent<VgGasFilterComponent, VgNanoActionEvent>(OnFilterAction);
        SubscribeLocalEvent<VgGasMixerComponent, VgNanoDataEvent>(OnMixerData);
        SubscribeLocalEvent<VgGasMixerComponent, VgNanoActionEvent>(OnMixerAction);
    }

    private void OpenUi<T>(Entity<T> ent, ref ActivateInWorldEvent args) where T : IComponent
    {
        if (args.Handled || !args.Complex || !Transform(ent).Anchored)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    private void OnGateActivate(Entity<VgPassiveGateComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        ent.Comp.Open = !ent.Comp.Open;
        SetIcon(ent, $"intact_{(ent.Comp.Open ? "on" : "off")}");
    }

    private static float Round(float value, float to) => MathF.Round(value / to) * to;

    private void OnPumpData(Entity<VgGasPumpComponent> ent, ref VgNanoDataEvent args)
    {
        args.Data = new
        {
            On = ent.Comp.On,
            Label = "Desirable output pressure:",
            Value = Round(ent.Comp.Target, 0.1f),
            Unit = "kPa",
            Max = VgGasPumpComponent.MaxPressure,
        };
    }

    private void OnPumpAction(Entity<VgGasPumpComponent> ent, ref VgNanoActionEvent args)
    {
        if (args.Action == "power")
            ent.Comp.On = !ent.Comp.On;
        else if (args.Action == "set" && args.TryGetFloat("value", out var pressure) && float.IsFinite(pressure))
            ent.Comp.Target = Math.Clamp(pressure, 0, VgGasPumpComponent.MaxPressure);
    }

    private void OnVolumePumpData(Entity<VgVolumePumpComponent> ent, ref VgNanoDataEvent args)
    {
        args.Data = new
        {
            On = ent.Comp.On,
            Label = "Desirable output flow rate:",
            Value = Round(ent.Comp.Rate, 0.1f),
            Unit = "l/s",
            Max = VgVolumePumpComponent.MaxRate,
        };
    }

    private void OnVolumePumpAction(Entity<VgVolumePumpComponent> ent, ref VgNanoActionEvent args)
    {
        if (args.Action == "power")
            ent.Comp.On = !ent.Comp.On;
        else if (args.Action == "set" && args.TryGetFloat("value", out var rate) && float.IsFinite(rate))
            ent.Comp.Rate = Math.Clamp(rate, 0, VgVolumePumpComponent.MaxRate);
    }

    private static string GasName(Gas gas) => gas switch
    {
        Gas.Oxygen => "Oxygen",
        Gas.Nitrogen => "Nitrogen",
        Gas.CarbonDioxide => "Carbon Dioxide",
        Gas.Plasma => "Plasma",
        Gas.NitrousOxide => "Nitrous Oxide",
        _ => gas.ToString(),
    };

    private void OnFilterData(Entity<VgGasFilterComponent> ent, ref VgNanoDataEvent args)
    {
        var c = ent.Comp;
        args.Data = new
        {
            On = c.On,
            Filtering = c.Filtered is { } f ? GasName(f) : "Nothing",
            Gases = VgGasIds.Ids.Select(kv => new { Id = kv.Key, Name = GasName(kv.Value), Selected = c.Filtered == kv.Value }).ToList(),
            Target = c.Target,
        };
    }

    private void OnFilterAction(Entity<VgGasFilterComponent> ent, ref VgNanoActionEvent args)
    {
        var c = ent.Comp;
        switch (args.Action)
        {
            case "power":
                c.On = !c.On;
                break;
            case "filter" when args.TryGetString("gas", out var id):
                c.Filtered = id == "nothing" ? null : VgGasIds.Find(id) ?? c.Filtered;
                break;
            case "set" when args.TryGetFloat("value", out var pressure) && float.IsFinite(pressure):
                c.Target = Math.Clamp(pressure, 0, 4500);
                break;
        }
    }

    private static string DirText(int dir) => dir switch
    {
        VgPipes.North => "north",
        VgPipes.South => "south",
        VgPipes.East => "east",
        _ => "west",
    };

    private void OnMixerData(Entity<VgGasMixerComponent> ent, ref VgNanoDataEvent args)
    {
        var c = ent.Comp;
        var ports = _nets.Ports(ent, Atmos(ent));
        args.Data = new
        {
            On = c.On,
            Target = c.Target,
            Node1 = Round(c.Node1, 0.01f),
            Node1Percent = MathF.Round(c.Node1 * 100),
            Node2 = Round(1 - c.Node1, 0.01f),
            Node2Percent = MathF.Round((1 - c.Node1) * 100),
            Dir1 = DirText(ports[0]),
            Dir2 = DirText(ports[1]),
        };
    }

    private void OnMixerAction(Entity<VgGasMixerComponent> ent, ref VgNanoActionEvent args)
    {
        var c = ent.Comp;
        switch (args.Action)
        {
            case "power":
                c.On = !c.On;
                break;
            case "set" when args.TryGetFloat("value", out var pressure) && float.IsFinite(pressure):
                c.Target = Math.Clamp(pressure, 0, 4500);
                break;
            case "node1" when args.TryGetFloat("d", out var d) && float.IsFinite(d):
                c.Node1 = Math.Clamp(c.Node1 + Math.Clamp(d, -0.1f, 0.1f), 0, 1);
                break;
        }
    }
}
