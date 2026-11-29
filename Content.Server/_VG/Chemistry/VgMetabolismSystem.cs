using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Species;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared._VG.Status;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     vg13 <c>reagents.metabolize()</c> on the bloodstream's chemical solution, once per Life() tick. Server-side,
///     since the bloodstream is.
/// </summary>
public sealed class VgMetabolismSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private readonly VgNutritionSystem _nutrition = default!;
    [Dependency] private readonly VgSpeciesSystem _species = default!;
    [Dependency] private readonly TemperatureSystem _temperature = default!;
    [Dependency] private readonly VgStatusSystem _status = default!;

    private readonly List<string> _present = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgMetabolismComponent, VgLifeTickEvent>(OnLifeTick);
        SubscribeLocalEvent<TemperatureComponent, VgGetBodyTemperatureEvent>(OnGetTemperature);
        SubscribeLocalEvent<TemperatureComponent, VgMoveBodyTemperatureEvent>(OnMoveTemperature);
    }

    private bool SpeciesAllows(EntityUid mob, VgReagentEffect effect)
    {
        if (effect.OnlySpecies == null && effect.ExceptSpecies == null)
            return true;

        var species = _species.Get(mob)?.ID;
        if (effect.OnlySpecies != null && (species == null || !effect.OnlySpecies.Contains(species)))
            return false;

        return effect.ExceptSpecies == null || species == null || !effect.ExceptSpecies.Contains(species);
    }

    private void OnGetTemperature(Entity<TemperatureComponent> ent, ref VgGetBodyTemperatureEvent args)
    {
        args.Temperature = ent.Comp.CurrentTemperature;
    }

    private void OnMoveTemperature(Entity<TemperatureComponent> ent, ref VgMoveBodyTemperatureEvent args)
    {
        var current = ent.Comp.CurrentTemperature;
        var target = args.Target;
        var next = current > target ? Math.Max(target, current - args.Rate) : Math.Min(target, current + args.Rate);
        _temperature.ForceChangeTemperature(ent, next, ent.Comp);
    }

    private void OnLifeTick(Entity<VgMetabolismComponent> ent, ref VgLifeTickEvent args)
    {
        if (!TryComp<BloodstreamComponent>(ent, out var bloodstream) ||
            !_solutions.ResolveSolution(ent.Owner, bloodstream.ChemicalSolutionName, ref bloodstream.ChemicalSolution, out var chemicals))
        {
            return;
        }

        // Dead mobs don't process anything, as the Life() tick stops for them in vg13.
        if (_mobState.IsDead(ent))
            return;

        var efficiency = LiverEfficiency(ent);
        var painResistance = 0f;

        _present.Clear();
        var contents = chemicals.Contents.Select(q => q.Reagent.Prototype).ToArray();
        foreach (var quantity in chemicals.Contents.ToArray())
        {
            var id = quantity.Reagent.Prototype;
            _present.Add(id);

            ent.Comp.Ticks.TryGetValue(id, out var tick);
            tick++;
            ent.Comp.Ticks[id] = tick;

            var metabolism = VgReagentPrototype.DefaultMetabolism;
            if (_proto.TryIndex<VgReagentPrototype>(id, out var vg))
            {
                metabolism = vg.Metabolism;
                painResistance += vg.PainResistance;
                if (vg.NutrimentFactor != 0)
                    _nutrition.AddNutrition(ent, vg.NutrimentFactor);
                var volume = quantity.Quantity;
                // vg13 runs on_mob_life() before metabolize() counts the tick, so effects see 0 on the first one.
                var vgTick = tick - 1;
                var args2 = new VgReagentArgs(EntityManager, ent, id, volume, vgTick, (reagent, amount) =>
                    _solutions.RemoveReagent(bloodstream.ChemicalSolution!.Value, reagent, FixedPoint2.New(amount)), contents,
                    reagent => chemicals.GetTotalPrototypeQuantity(reagent).Float(),
                    (reagent, amount) => _solutions.TryAddReagent(bloodstream.ChemicalSolution!.Value, reagent, FixedPoint2.New(amount), out _));

                foreach (var effect in vg.Effects)
                {
                    if (effect.InTickRange(vgTick) && SpeciesAllows(ent, effect) && (effect.Chance >= 100 || _random.Prob(effect.Chance / 100)))
                        effect.Apply(args2);
                }

                var overdosing = vg.OverdoseAmount > 0 && volume.Float() >= vg.OverdoseAmount ||
                                 vg.OverdoseTick > 0 && vgTick >= vg.OverdoseTick;
                if (overdosing)
                {
                    // vg13 on_overdose() defaults to adjustToxLoss(1).
                    if (vg.OverdoseEffects.Count == 0)
                        new VgAdjustDamage { Type = "Toxin", Amount = 1, Flat = true }.Apply(args2);

                    foreach (var effect in vg.OverdoseEffects)
                    {
                        if (effect.Chance >= 100 || _random.Prob(effect.Chance / 100))
                            effect.Apply(args2);
                    }
                }
            }

            // vg13 liver.metabolize_reagent(): metabolism * efficiency.
            _solutions.RemoveReagent(bloodstream.ChemicalSolution!.Value, id, FixedPoint2.New(metabolism * efficiency));
        }

        _status.SetPainResistance(ent, painResistance);

        // Reagents that left the body forget how long they were in it.
        if (ent.Comp.Ticks.Count > _present.Count)
        {
            foreach (var id in ent.Comp.Ticks.Keys.ToArray())
            {
                if (!_present.Contains(id))
                    ent.Comp.Ticks.Remove(id);
            }
        }
    }

    /// <summary>
    ///     vg13 liver <c>efficiency</c>. Bodies without a liver (non-humans in vg13) metabolise at the base rate.
    /// </summary>
    private float LiverEfficiency(EntityUid uid)
    {
        // TODO VG: species liver efficiencies and per-reagent reagent_efficiencies; vg13's default liver is 1.
        return 1;
    }
}
