using Content.Shared._VG.Atmos.Pipes;
using Content.Shared.Atmos;
using Content.Shared.Interaction;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Atmos.Pipes;

// vg13's heat movers: heat-exchanging pipes (he_pipes.dm), the thermal plate, the heat exchanger and the thermoelectric
// cooler (heat_pump.dm).
public sealed partial class VgAtmosDeviceSystem
{
    /// <summary>vg13 NO_GAS and SOME_GAS: moles in a tile under which a heat mover radiates, or does nothing.</summary>
    private const float NoGas = 0.01f;
    private const float SomeGas = 1f;
    /// <summary>vg13 ENERGY_MULT: the energy per unit of radiation capacity space takes it to.</summary>
    private const float EnergyMult = 6.4f;
    /// <summary>vg13 CELL_VOLUME.</summary>
    private const float CellVolume = 2500f;
    /// <summary>vg13 process_margin: a cooler within 1% of its most rests.</summary>
    private const float ProcessMargin = 0.99f;

    private void InitializeHeat()
    {
        SubscribeLocalEvent<VgHeatPipeComponent, VgPipeProcessEvent>(OnHeatPipeProcess);
        SubscribeLocalEvent<VgThermalPlateComponent, VgPipeProcessEvent>(OnPlateProcess);
        SubscribeLocalEvent<VgHeatExchangerComponent, VgPipeProcessEvent>(OnExchangerProcess);
        SubscribeLocalEvent<VgHeatPumpComponent, VgPipeProcessEvent>(OnHeatPumpProcess);
        SubscribeLocalEvent<VgHeatPumpComponent, VgAtmosSignalEvent>(OnHeatPumpSignal);
        SubscribeLocalEvent<VgHeatPumpComponent, ActivateInWorldEvent>(OnHeatPumpActivate);
    }

    private float Capacity(GasMixture mix) => _atmos.GetHeatCapacity(mix, true);

    /// <summary>vg13 add_thermal_energy(): adds heat, not going below <paramref name="boundary"/>; returns what it added.</summary>
    private float AddThermalEnergy(GasMixture mix, float energy, float boundary = Atmospherics.TCMB)
    {
        var capacity = Capacity(mix);
        if (capacity <= 0)
            return 0;
        var temperature = MathF.Max(mix.Temperature + energy / capacity, boundary);
        var added = (temperature - mix.Temperature) * capacity;
        mix.Temperature = temperature;
        return added;
    }

    /// <summary>Evens out the temperature of <paramref name="a"/> and <paramref name="b"/>, as vg13's heat movers.</summary>
    private void ShareHeat(GasMixture a, GasMixture b)
    {
        var capacity = Capacity(a) + Capacity(b);
        if (capacity <= 0)
            capacity = 1;
        var final = (a.Temperature * Capacity(a) + b.Temperature * Capacity(b)) / capacity;
        a.Temperature = final;
        b.Temperature = final;
    }

    /// <summary>vg13 radiate(): the gas evens out with space's fixed radiation capacity.</summary>
    private void Radiate(GasMixture removed, float radiationCapacity)
    {
        var capacity = Capacity(removed) + radiationCapacity;
        removed.Temperature = (removed.Temperature * Capacity(removed) + radiationCapacity * EnergyMult) / capacity;
    }

    /// <summary>The moles in the tile, scaled to a vg13 cell (molar_density() * CELL_VOLUME).</summary>
    private static float TileMoles(GasMixture? room) =>
        room == null || room.Volume <= 0 ? 0 : room.TotalMoles / room.Volume * CellVolume;

    #region Heat-exchanging pipes

    private void OnHeatPipeProcess(Entity<VgHeatPipeComponent> ent, ref VgPipeProcessEvent args)
    {
        if (_nets.PipeAir(ent) is not { } internalAir)
            return;
        var atmos = Atmos(ent);
        Glow(ent, atmos, internalAir.Temperature);
        if (atmos.Shape == VgAtmosShape.Junction)
        {
            // vg13 junction update_icon(): "intact", or "exposed<node1><node2>".
            var ports = _nets.Ports(ent, atmos);
            var have1 = (atmos.Connected & ports[0]) != 0;
            var have2 = (atmos.Connected & ports[1]) != 0;
            SetIcon(ent, have1 && have2 ? "intact" : $"exposed{(have1 ? 1 : 0)}{(have2 ? 1 : 0)}");
        }

        var room = Room(ent);
        var moles = TileMoles(room);
        if (moles < NoGas)
        {
            if (internalAir.Volume <= 0)
                return;
            var removed = internalAir.RemoveRatio(atmos.Volume / internalAir.Volume);
            Radiate(removed, ent.Comp.RadiationCapacity);
            _atmos.Merge(internalAir, removed);
            _nets.TouchPipe(ent);
            return;
        }
        if (moles < SomeGas || internalAir.TotalMoles <= 0 || room == null)
            return;

        var externalRemoved = room.Remove(0.25f * room.TotalMoles);
        var internalRemoved = internalAir.RemoveRatio(atmos.Volume / internalAir.Volume);
        ShareHeat(internalRemoved, externalRemoved);
        _atmos.Merge(room, externalRemoved);
        _atmos.Merge(internalAir, internalRemoved);
        _nets.TouchPipe(ent);
    }

    /// <summary>vg13's glow: from 500 K the pipe takes the colour of its heat, scaled up to 2000 K; red heat gives light.</summary>
    private void Glow(Entity<VgHeatPipeComponent> ent, VgAtmosComponent atmos, float temperature)
    {
        if (temperature <= 0)
            return;
        if ((ent.Comp.IconTemperature > 500 || temperature > 500) && MathF.Abs(temperature - ent.Comp.IconTemperature) > 10)
        {
            ent.Comp.IconTemperature = temperature;
            var (r, g, b) = HeatColor(temperature);
            if (temperature < 2000)
            {
                var scale = MathF.Max(temperature - 500, 0) / 1500;
                r = 64 + (r - 64) * scale;
                g = 64 + (g - 64) * scale;
                b = 64 + (b - 64) * scale;
            }
            atmos.Color = new Color(r / 255f, g / 255f, b / 255f);
            Dirty(ent, atmos);
        }
        _lights.SetEnabled(ent, temperature >= 673.15f);
    }

    /// <summary>vg13 heat2color_r/g/b: a black body's colour.</summary>
    public static (float R, float G, float B) HeatColor(float kelvin)
    {
        var t = kelvin / 100;
        var r = t <= 66 ? 255 : Math.Clamp(329.698727446f * MathF.Pow(t - 60, -0.1332047592f), 0, 255);
        var g = t <= 66
            ? Math.Clamp(99.4708025861f * MathF.Log(t) - 161.1195681661f, 0, 255)
            : Math.Clamp(288.1221695283f * MathF.Pow(t - 60, -0.0755148492f), 0, 255);
        var b = t >= 66 ? 255 : t <= 16 ? 0 : Math.Clamp(138.5177312231f * MathF.Log(t - 10) - 305.0447927307f, 0, 255);
        return (r, g, b);
    }

    #endregion

    #region Thermal plate and heat exchanger

    private void OnPlateProcess(Entity<VgThermalPlateComponent> ent, ref VgPipeProcessEvent args)
    {
        var atmos = Atmos(ent);
        SetIcon(ent, Exposed(ent) ? "off" : "hoff");
        var air = atmos.Air[0];
        var room = Room(ent);
        var moles = TileMoles(room);
        if (moles < NoGas)
        {
            var radiated = air.RemoveRatio(0.25f);
            Radiate(radiated, ent.Comp.RadiationCapacity);
            _atmos.Merge(air, radiated);
            _nets.Touch(ent, 0);
            return;
        }
        if (moles < SomeGas || room == null)
            return;

        var internalRemoved = air.RemoveRatio(0.25f);
        var externalRemoved = room.Remove(0.25f * room.TotalMoles);
        ShareHeat(internalRemoved, externalRemoved);
        _atmos.Merge(room, externalRemoved);
        _atmos.Merge(air, internalRemoved);
        _nets.Touch(ent, 0);
    }

    private void OnExchangerProcess(Entity<VgHeatExchangerComponent> ent, ref VgPipeProcessEvent args)
    {
        SetIcon(ent, "main");
        var partner = FindPartner(ent);
        // vg13: once a cycle for the pair.
        if (partner is not { } other || ent.Comp.LastCycle == _timing.CurTime)
            return;
        ent.Comp.LastCycle = _timing.CurTime;
        if (TryComp<VgHeatExchangerComponent>(other, out var otherComp))
            otherComp.LastCycle = _timing.CurTime;

        var air = Atmos(ent).Air[0];
        var otherAir = Atmos(other).Air[0];
        var old = air.Temperature;
        var otherOld = otherAir.Temperature;
        if (Capacity(air) + Capacity(otherAir) > 0)
            ShareHeat(air, otherAir);
        if (MathF.Abs(old - air.Temperature) > 1)
            _nets.Touch(ent, 0);
        if (MathF.Abs(otherOld - otherAir.Temperature) > 1)
            _nets.Touch(other, 0);
    }

    /// <summary>vg13 initialize(): the exchanger behind it, facing it.</summary>
    private EntityUid? FindPartner(Entity<VgHeatExchangerComponent> ent)
    {
        if (ent.Comp.Partner is { } known && Exists(known) && Transform(known).Anchored)
            return known;
        ent.Comp.Partner = null;
        var xform = Transform(ent);
        if (!xform.Anchored || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;
        var dir = VgPipes.FromAngle(xform.LocalRotation);
        var back = VgPipes.Reverse(dir);
        var tile = _maps.TileIndicesFor(grid, gridComp, xform.Coordinates) + VgPipes.Offset(back);
        foreach (var uid in _maps.GetAnchoredEntities(grid, gridComp, tile))
        {
            if (!TryComp<VgHeatExchangerComponent>(uid, out var other) ||
                VgPipes.FromAngle(Transform(uid).LocalRotation) != dir)
            {
                continue;
            }
            ent.Comp.Partner = uid;
            other.Partner = ent;
            return uid;
        }
        return null;
    }

    #endregion

    #region Thermoelectric cooler

    private void HeatPumpIcon(Entity<VgHeatPumpComponent> ent)
    {
        SetIcon(ent, ent.Comp.On && Powered(ent) ? "intact_on" : "intact_off");
    }

    private void OnHeatPumpProcess(Entity<VgHeatPumpComponent> ent, ref VgPipeProcessEvent args)
    {
        HeatPumpIcon(ent);
        if (!ent.Comp.On || !Powered(ent))
            return;
        var atmos = Atmos(ent);
        var air1 = atmos.Air[0];
        var air2 = atmos.Air[1];
        if (air1.TotalMoles <= 0 || air2.TotalMoles <= 0)
            return;

        var mtd = ent.Comp.MtdLimit * (1 - 1 / (1 + air2.Temperature * ent.Comp.MtdSlopeAtZero / ent.Comp.MtdLimit));
        if (air2.Temperature - air1.Temperature >= mtd * ProcessMargin)
            return;
        var transfer = (air1.Temperature - air2.Temperature + mtd) / (1 / Capacity(air1) + 1 / Capacity(air2));
        transfer = -AddThermalEnergy(air1, -transfer, 0);
        AddThermalEnergy(air2, transfer);
        _nets.Touch(ent, 0);
        _nets.Touch(ent, 1);
    }

    private void OnHeatPumpSignal(Entity<VgHeatPumpComponent> ent, ref VgAtmosSignalEvent args)
    {
        var d = args.Data;
        switch (d.GetValueOrDefault("command"))
        {
            case "cooler_on":
                ent.Comp.On = true;
                break;
            case "cooler_off":
                ent.Comp.On = false;
                break;
            case "cooler_set":
                ent.Comp.On = Has(d, "state", out var state) && state != 0;
                break;
            case "cooler_toggle":
                ent.Comp.On = !ent.Comp.On;
                break;
        }
        HeatPumpIcon(ent);
    }

    /// <summary>vg13 attack_hand(): toggle_status().</summary>
    private void OnHeatPumpActivate(Entity<VgHeatPumpComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        ent.Comp.On = !ent.Comp.On;
        HeatPumpIcon(ent);
    }

    #endregion
}
