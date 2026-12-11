using Content.Shared._VG.Atmos.Pipes;
using Content.Shared._VG.NanoUI;
using Content.Shared.Atmos;
using Content.Shared.Interaction;

namespace Content.Server._VG.Atmos.Pipes;

// vg13 trinary/pressure_valve.dm: the manual and digital conditional valves.
public sealed partial class VgAtmosDeviceSystem
{
    private void InitializeConditionalValve()
    {
        SubscribeLocalEvent<VgConditionalValveComponent, MapInitEvent>((uid, c, _) => ApplyConditional((uid, c)));
        SubscribeLocalEvent<VgConditionalValveComponent, VgPipeProcessEvent>(OnConditionalProcess);
        SubscribeLocalEvent<VgConditionalValveComponent, VgAtmosSignalEvent>(OnConditionalSignal);
        SubscribeLocalEvent<VgConditionalValveComponent, ActivateInWorldEvent>(OpenUi);
        SubscribeLocalEvent<VgConditionalValveComponent, VgNanoDataEvent>(OnConditionalData);
        SubscribeLocalEvent<VgConditionalValveComponent, VgNanoActionEvent>(OnConditionalAction);
    }

    /// <summary>The port on a side: "LEFT" is behind it, "CENTER" its right, "RIGHT" ahead.</summary>
    private GasMixture Side(Entity<VgConditionalValveComponent> ent, string side)
    {
        var atmos = Atmos(ent);
        var mirrored = atmos.Shape == VgAtmosShape.TrinaryMirrored;
        return side switch
        {
            "LEFT" => atmos.Air[mirrored ? 2 : 0],
            "RIGHT" => atmos.Air[mirrored ? 0 : 2],
            _ => atmos.Air[1],
        };
    }

    private float Value(Entity<VgConditionalValveComponent> ent, GasMixture air) =>
        ent.Comp.Mode == "TEMPERATURE" ? air.Temperature : air.Pressure;

    private void OnConditionalProcess(Entity<VgConditionalValveComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        var open = false;
        if (c.Enabled)
        {
            var input = Value(ent, Side(ent, c.Control));
            var threshold = c.Threshold is "LEFT" or "RIGHT" ? Value(ent, Side(ent, c.Threshold)) : c.Constant;
            open = c.Above ? input > threshold : input < threshold;
        }
        if (open != c.Open)
        {
            c.Open = open;
            ApplyConditional(ent);
        }
    }

    /// <summary>vg13 open()/close() and update_icon().</summary>
    private void ApplyConditional(Entity<VgConditionalValveComponent> ent)
    {
        var c = ent.Comp;
        var atmos = Atmos(ent);
        // Open, ports 1 and 3 are one network.
        int[]? groups = c.Open ? [0, 1, 0] : null;
        if (!(atmos.Groups ?? []).AsSpan().SequenceEqual(groups ?? []))
        {
            atmos.Groups = groups;
            _nets.MarkDirty(ent);
        }

        var p = c.Digital ? "pvalve_d" : "pvalve";
        var overlays = new List<string>();
        if (c.Enabled)
            overlays.Add($"{p}_enabled");
        if (c.Open)
            overlays.Add($"{p}_open");
        if (!c.Above)
            overlays.Add($"{p}_switch");
        overlays.Add($"{p}_mode_{c.Mode}");
        if (c.Control == "LEFT" || c.Threshold == "LEFT")
            overlays.Add($"{p}_switch_LEFT");
        if (c.Control == "RIGHT" || c.Threshold == "RIGHT")
            overlays.Add($"{p}_switch_RIGHT");
        SetIcon(ent, p, overlays.ToArray());
    }

    private void OnConditionalSignal(Entity<VgConditionalValveComponent> ent, ref VgAtmosSignalEvent args)
    {
        if (!ent.Comp.Digital || args.Data.GetValueOrDefault("command") != "enable")
            return;
        ent.Comp.Enabled = Has(args.Data, "enable", out var enable) && enable != 0;
        if (!ent.Comp.Enabled)
            ent.Comp.Open = false;
        ApplyConditional(ent);
    }

    private string SideName(Entity<VgConditionalValveComponent> ent, string side)
    {
        var dir = VgPipes.FromAngle(Transform(ent).LocalRotation);
        return DirText(side switch
        {
            "LEFT" => VgPipes.Reverse(dir),
            "CENTER" => VgPipes.TurnRight(dir),
            _ => dir,
        });
    }

    private void OnConditionalData(Entity<VgConditionalValveComponent> ent, ref VgNanoDataEvent args)
    {
        var c = ent.Comp;
        args.Data = new
        {
            Enabled = c.Enabled,
            Above = c.Above,
            Mode = c.Mode,
            Unit = c.Mode == "TEMPERATURE" ? "K" : "kPA",
            Constant = c.Constant,
            Control = c.Control,
            Threshold = c.Threshold,
            Left = SideName(ent, "LEFT"),
            Center = SideName(ent, "CENTER"),
            Right = SideName(ent, "RIGHT"),
        };
    }

    private void OnConditionalAction(Entity<VgConditionalValveComponent> ent, ref VgNanoActionEvent args)
    {
        var c = ent.Comp;
        switch (args.Action)
        {
            case "toggle_enabled":
                c.Enabled = !c.Enabled;
                if (!c.Enabled)
                    c.Open = false;
                break;
            case "toggle_condition":
                c.Above = !c.Above;
                break;
            case "set_mode" when args.TryGetString("mode", out var mode) && mode is "PRESSURE" or "TEMPERATURE":
                c.Mode = mode;
                break;
            case "set_control" when args.TryGetString("side", out var side) && side is "LEFT" or "CENTER" or "RIGHT":
                c.Control = side;
                break;
            case "set_threshold" when args.TryGetString("side", out var source) && source is "LEFT" or "CONSTANT" or "RIGHT":
                c.Threshold = source;
                break;
            case "set_constant" when args.TryGetFloat("value", out var value) && float.IsFinite(value):
                c.Constant = MathF.Max(0, value);
                break;
            default:
                return;
        }
        ApplyConditional(ent);
    }
}
