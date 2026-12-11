using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared.Atmos;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13's pressure tank (unary/tank.dm): a unary device of 2500 L on vg13's pipe networks, filled at 45 atm with
///     its gases when made.
/// </summary>
public sealed partial class VgPipeTankSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPipeTankComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgPipeTankComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<VgAtmosComponent>(ent, out var atmos) || atmos.Air.Length == 0)
        {
            Log.Error($"{ToPrettyString(ent)}: a pressure tank without a pipe port.");
            return;
        }

        var air = atmos.Air[0];
        air.Temperature = ent.Comp.Temperature;
        if (ent.Comp.Gases.Count == 0)
            return;

        // vg13: moles = pressure * volume / (R * T), split by the mixture's fractions.
        var total = ent.Comp.Pressure * air.Volume / (Atmospherics.R * ent.Comp.Temperature);
        var fractions = 0f;
        foreach (var f in ent.Comp.Gases.Values)
            fractions += f;
        var fill = new GasMixture(air.Volume) { Temperature = ent.Comp.Temperature };
        foreach (var (gas, fraction) in ent.Comp.Gases)
            fill.AdjustMoles(gas, total * fraction / fractions);
        _atmosphere.Merge(air, fill);
    }
}
