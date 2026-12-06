using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Popups;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.FixedPoint;
using Content.Shared.Power;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>
///     vg13 hydroponics trays (hydro_tray.dm, hydro_tray_process.dm, hydroponics_reagents.dm,
///     hydroponics_mutations.dm), at vg13's numbers: reagents are worked through every machinery tick (2 s), the plant
///     lives a cycle every 15 s.
/// </summary>
public sealed partial class VgHydroTraySystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private GasTankSystem _gasTank = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgGrownSystem _grown = default!;
    [Dependency] private Vines.VgVineSystem _vines = default!;
    [Dependency] private SeedMobs.VgSeedMobSystem _seedMobs = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 HYDRO_SPEED_MULTIPLIER.</summary>
    private const float Speed = 1f;

    /// <summary>The plants weeds bring in (vg13 weed_invasion()).</summary>
    private static readonly ProtoId<VgSeedPrototype>[] Weeds =
    [
        "VgSeedReishi", "VgSeedNettle", "VgSeedAmanita", "VgSeedMushrooms", "VgSeedPlumphelmet", "VgSeedTowercap",
        "VgSeedHarebells", "VgSeedDandelions", "VgSeedGlowshroom", "VgSeedGrass",
    ];

    /// <summary>Uids of new lines (vg13 SSplant.seeds.len + 1); prototypes take the first numbers.</summary>
    private int _lastUid;

    public override void Initialize()
    {
        base.Initialize();
        InitializeInteraction();
        SubscribeLocalEvent<VgHydroTrayComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgHydroTrayComponent, PowerChangedEvent>(OnPowerChanged);
        _lastUid = 0;
        foreach (var _ in _proto.EnumeratePrototypes<VgSeedPrototype>())
            _lastUid++;
    }

    private void OnMapInit(Entity<VgHydroTrayComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ent.Comp.ProcessDelay;
        ent.Comp.NextCycle = _timing.CurTime + ent.Comp.CycleDelay;
        if (ent.Comp.Seed == null && ent.Comp.SeedProto is { } proto && _proto.TryIndex(proto, out var seed))
            ent.Comp.Seed = seed.Seed.Clone();
        UpdateAppearance(ent);
    }

    private void OnPowerChanged(Entity<VgHydroTrayComponent> ent, ref PowerChangedEvent args)
    {
        CheckLight(ent);
        UpdateAppearance(ent);
    }

    public bool Powered(EntityUid uid) => _power.IsPowered(uid);

    // ------------------------------------------------------------------ process()

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgHydroTrayComponent>();
        while (query.MoveNext(out var uid, out var tray))
        {
            if (now < tray.NextProcess && !tray.ForceUpdate)
                continue;
            tray.NextProcess = now + tray.ProcessDelay;
            Process((uid, tray));
        }
    }

    private void Process(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        ProcessReagents(ent);
        TopUpAir(ent);

        var now = _timing.CurTime;
        if (tray.ForceUpdate)
            tray.ForceUpdate = false;
        else if (now < tray.NextCycle)
        {
            UpdateAppearance(ent);
            return;
        }

        tray.NextCycle = now + tray.CycleDelay;
        Cycle(ent);
        UpdateAppearance(ent, advance: true);
    }

    /// <summary>One plant cycle (the rest of vg13 process(), every cycledelay).</summary>
    private void Cycle(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        if (tray.Pollination <= 0)
            tray.Bees = false;
        else
        {
            tray.Pollination--;
            tray.Bees = true;
        }

        // Weeds like water and nutrients.
        if (tray.WaterLevel > VgHydroTrayComponent.LevelMax / 5 && tray.NutrientLevel > VgHydroTrayComponent.LevelMax / 5)
        {
            if (tray.Seed == null && _random.Prob(0.05f))
                AddWeeds(ent, Speed * tray.WeedCoefficient);
            else if (_random.Prob(0.02f))
                AddWeeds(ent, Speed * tray.WeedCoefficient);
        }

        if (tray.WeedLevel >= VgHydroTrayComponent.LevelMax && _random.Prob(0.1f))
        {
            if (tray.Seed == null || tray.WeedLevel >= tray.Seed.WeedTolerance + 20 || tray.Dead)
                WeedInvasion(ent);
        }

        var environment = Environment(ent);
        if (tray.Seed is not { } seed || tray.Dead)
            return;

        if (_random.Prob(0.01f))
            AddPests(ent, Speed * tray.WeedCoefficient / 2);

        // Bees help the plant along.
        if (tray.Bees && tray.Age >= seed.Maturation && _random.Prob(0.5f))
        {
            if (tray.Harvest > 0)
                tray.SkipAging++;
            else
                tray.LastProduce--;
        }

        if (tray.SkipAging > 0)
            tray.SkipAging--;
        else if (_random.Prob(0.8f))
            tray.Age += 1 * Speed;

        if (seed.Immutable == -1 && _random.Prob(0.05f))
            Mutate(ent);
        seed = tray.Seed!;

        if (_random.Prob(0.25f))
        {
            if (seed.NutrientConsumption > 0)
                AddNutrient(ent, -seed.NutrientConsumption * Speed);
            if (seed.FluidConsumption > 0)
            {
                if (seed.ToxinAffinity < 5)
                    AddWater(ent, -seed.FluidConsumption * Speed);
                else if (seed.ToxinAffinity <= 7)
                {
                    AddWater(ent, -seed.FluidConsumption * Speed / 2);
                    AddToxins(ent, -seed.FluidConsumption * Speed / 2);
                }
                else
                    AddToxins(ent, -seed.FluidConsumption * Speed);
            }
        }

        if (tray.Seed == null || tray.Dead)
            return;

        // A plant aged back past its planting turns back into a packet.
        if (tray.Age < 0)
        {
            SpawnPacket(ent, Transform(ent).Coordinates);
            RemovePlant(ent);
            return;
        }

        if (seed.Products.Count > 0)
        {
            if (tray.Age > seed.Production)
            {
                if (tray.Age - tray.LastProduce > seed.Production)
                {
                    if (tray.Harvest == 0)
                    {
                        tray.Harvest = 1;
                        tray.LastProduce = tray.Age;
                        if (seed.HarvestRepeat == 2)
                            AutoHarvest(ent);
                    }
                    else if (tray.Harvest < seed.MaturationMax)
                    {
                        tray.Harvest++;
                        tray.LastProduce = tray.Age;
                    }
                }
            }
            else if (tray.Harvest > 0)
            {
                tray.Harvest--;
                UpdateProduct(seed, tray.Harvest);
                tray.LastProduce = tray.Age;
            }
        }

        if (tray.Seed == null)
            return;

        ProcessHealth(ent);
        if (tray.Seed == null || tray.Dead)
            return;
        CheckLight(ent);
        if (environment != null)
        {
            CheckGasses(ent, environment);
            CheckKpa(ent, environment);
            CheckTemperature(ent, environment);
        }

        // vg13: a spreading line may grow out of its tray as vines.
        if (tray.Seed is { } grown && !tray.Dead && TrySpread(ent, grown))
            _vines.SpreadFromTray(ent, grown, tray.SeedProto);
    }

    /// <summary>vg13 try_spread(): a hungry or thirsty vine climbs out, one cycle in five.</summary>
    private bool TrySpread(Entity<VgHydroTrayComponent> ent, VgSeedData seed)
    {
        var tray = ent.Comp;
        if (seed.Spread == 0 || _random.Prob(0.8f) || tray.LidClosed || tray.Age < seed.Maturation)
            return false;
        if (seed.Hematophage || seed.Voracious > 0)
            return true;
        const float well = VgHydroTrayComponent.LevelMax * 0.8f;
        if (tray.NutrientLevel < well)
            return true;
        if (seed.ToxinAffinity < 5)
            return tray.WaterLevel < well;
        if (seed.ToxinAffinity <= 7)
            return tray.WaterLevel < well || tray.ToxinLevel < well;
        return tray.ToxinLevel < well;
    }

    /// <summary>The air the plant lives in: the sealed air under a shut lid, else the tile's.</summary>
    private GasMixture? Environment(Entity<VgHydroTrayComponent> ent)
    {
        if (ent.Comp.LidClosed)
        {
            if (ent.Comp.Air == null)
                SealAir(ent);
            return ent.Comp.Air;
        }

        return _atmos.GetContainingMixture(ent.Owner, ignoreExposed: true, excite: true);
    }

    public void AffectGrowth(Entity<VgHydroTrayComponent> ent, float amount)
    {
        var tray = ent.Comp;
        if (tray.Seed is not { } seed)
            return;

        if (amount > 0)
        {
            if (tray.Age < seed.Maturation)
                tray.Age += amount;
            else if (tray.Harvest == 0 && !MathHelper.CloseTo(seed.Yield, -1))
                tray.LastProduce -= amount;
        }
        else
        {
            if (tray.Age < seed.Maturation)
                tray.SkipAging++;
            else if (tray.Harvest == 0 && !MathHelper.CloseTo(seed.Yield, -1))
                tray.LastProduce += amount;
        }
    }

    private void ProcessHealth(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        var seed = tray.Seed!;
        var sum = 0f;
        var healthmod = _random.Next(1, 4) * Speed;
        const float max = VgHydroTrayComponent.LevelMax;

        if (_random.Prob(0.35f))
        {
            if (tray.NutrientLevel > max / 5)
                sum += healthmod;
            if (seed.ToxinAffinity < 5 && tray.WaterLevel > max / 5)
                sum += healthmod;
            else if (seed.ToxinAffinity >= 5 && seed.ToxinAffinity <= 7 && tray.WaterLevel > max / 10 && tray.ToxinLevel > max / 10)
                sum += healthmod;
            else if (seed.ToxinAffinity > 7 && tray.ToxinLevel > max / 5)
                sum += healthmod;
        }

        if (seed.ToxinAffinity < 5 && tray.ToxinLevel > max / 5)
            sum -= healthmod * (5 - seed.ToxinAffinity);

        if (tray.MissingGas > 0)
            sum -= tray.MissingGas * healthmod;
        if (tray.ImproperHeat)
            sum -= healthmod;
        if (tray.ImproperLight)
        {
            sum -= healthmod;
            if (_random.Prob(0.35f))
                AffectGrowth(ent, -1);
        }

        if (tray.ImproperKpa)
            sum -= healthmod;

        if (tray.PestLevel > 0)
        {
            if (seed.Voracious > 0)
            {
                sum += Speed;
                AddPests(ent, -Speed * tray.WeedCoefficient);
            }
            else if (tray.PestLevel > seed.PestTolerance)
                sum -= Speed;
        }

        if (tray.WeedLevel > 0)
        {
            if (seed.Voracious > 0)
            {
                sum += Speed;
                AddWeeds(ent, -Speed * tray.WeedCoefficient);
            }
            else if (tray.WeedLevel > seed.WeedTolerance)
                sum -= Speed;
        }

        if (tray.Age > seed.Lifespan)
            sum -= _random.Next(3, 6) * Speed;

        AddHealth(ent, sum);
    }

    // ------------------------------------------------------------------ environment checks

    /// <summary>
    ///     vg13 check_light(): the tray's glow (its light and a bioluminescent plant's), and whether the plant has the
    ///     light it likes. SS14's server has no light levels, so a tile counts as vg13's unlit-area default, 5, plus 3
    ///     under a working tray light.
    /// </summary>
    private void CheckLight(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        var on = tray.LightOn && !tray.Simple && Powered(ent);
        var range = on ? tray.InternalLightRange : 0f;
        Color? colour = null;
        if (tray.Seed is { Biolum: true } glow && !tray.Dead)
        {
            range += 1 + MathF.Ceiling(glow.Potency / 10f);
            colour = glow.BiolumColour;
        }

        var light = _light.EnsureLight(ent);
        _light.SetEnabled(ent, range > 0, light);
        if (range > 0)
        {
            _light.SetRadius(ent, range + 0.5f, light);
            _light.SetColor(ent, colour ?? Color.FromHex("#FFF4D6"), light);
        }

        tray.LastLight = 5f + (on ? 3f : 0f);
        if (tray.Seed is { } seed)
            tray.ImproperLight = !seed.Biolum && MathF.Abs(tray.LastLight - seed.IdealLight) > seed.LightTolerance;
    }

    private void CheckGasses(Entity<VgHydroTrayComponent> ent, GasMixture environment)
    {
        var tray = ent.Comp;
        var seed = tray.Seed!;
        if (seed.ConsumeGasses.Count > 0)
        {
            tray.MissingGas = 0;
            foreach (var (gas, amount) in seed.ConsumeGasses)
            {
                if (environment.GetMoles(gas) < amount)
                {
                    if (!seed.GasAbsorb)
                        tray.MissingGas++;
                    continue;
                }

                if (seed.GasAbsorb && seed.Potency < 200)
                {
                    CheckForDivergence(ent, true);
                    seed = tray.Seed!;
                    seed.Potency += 0.2f;
                }

                environment.AdjustMoles(gas, -amount);
            }
        }

        if (seed.ExudeGasses.Count > 0)
        {
            foreach (var (gas, amount) in seed.ExudeGasses)
                environment.AdjustMoles(gas, MathF.Max(1, MathF.Round(amount * MathF.Round(seed.Potency) / seed.ExudeGasses.Count)));
        }
    }

    private void CheckKpa(Entity<VgHydroTrayComponent> ent, GasMixture environment)
    {
        var seed = ent.Comp.Seed!;
        var pressure = environment.Pressure;
        ent.Comp.ImproperKpa = pressure < seed.LowKpaTolerance || pressure > seed.HighKpaTolerance;
    }

    private void CheckTemperature(Entity<VgHydroTrayComponent> ent, GasMixture environment)
    {
        var seed = ent.Comp.Seed!;
        ent.Comp.LastTemperature = environment.Temperature;
        if (MathF.Abs(environment.Temperature - seed.IdealHeat) <= seed.HeatTolerance)
        {
            ent.Comp.ImproperHeat = false;
            return;
        }

        ent.Comp.ImproperHeat = true;
        if (seed.AlterTemp == 0 || environment.Immutable)
            return;

        // vg13: the energy needed to reach the ideal temperature, capped at potency * 60 * MOLES_CELLSTANDARD.
        var cap = seed.Potency * 60f * Atmospherics.MolesCellStandard;
        var capacity = _atmos.GetHeatCapacity(environment, true);
        var change = Math.Clamp((seed.IdealHeat - environment.Temperature) * capacity, -cap, cap);
        if (capacity > 0)
            environment.Temperature += change / capacity;
    }

    // ------------------------------------------------------------------ levels (hydroponics_reagents.dm)

    public void AddNutrient(Entity<VgHydroTrayComponent> ent, float amount, bool bloody = false)
    {
        var tray = ent.Comp;
        if (amount == 0)
            return;
        if (amount < 0)
        {
            tray.NutrientLevel = MathF.Round(MathF.Max(0, tray.NutrientLevel + amount), 2);
            if (tray.NutrientLevel < 1)
            {
                AddHealth(ent, -_random.Next(1, 4) * Speed);
                AffectGrowth(ent, -1);
            }

            return;
        }

        if (tray.Seed is { Hematophage: false } && bloody)
            return;
        if (tray.Seed is { Hematophage: true } && !bloody)
            return;
        tray.NutrientLevel = MathF.Round(MathF.Min(tray.NutrientLevel + amount, VgHydroTrayComponent.LevelMax), 2);
    }

    public void AddWater(Entity<VgHydroTrayComponent> ent, float amount)
    {
        var tray = ent.Comp;
        if (amount == 0)
            return;
        if (amount > 0)
        {
            tray.WaterLevel = MathF.Round(MathF.Min(tray.WaterLevel + amount, VgHydroTrayComponent.LevelMax), 2);
            tray.ToxinLevel = MathF.Round(MathF.Max(tray.ToxinLevel - amount / 2, 0), 2);
            return;
        }

        tray.WaterLevel = MathF.Round(MathF.Max(0, tray.WaterLevel + amount), 2);
        if (tray.WaterLevel < 1)
        {
            AddHealth(ent, -_random.Next(1, 4) * Speed);
            AffectGrowth(ent, -1);
        }
    }

    public void AddPests(Entity<VgHydroTrayComponent> ent, float amount)
    {
        if (amount == 0)
            return;
        ent.Comp.PestLevel = MathF.Round(Math.Clamp(ent.Comp.PestLevel + amount, 0, VgHydroTrayComponent.LevelMax));
    }

    public void AddWeeds(Entity<VgHydroTrayComponent> ent, float amount)
    {
        if (amount == 0)
            return;
        ent.Comp.WeedLevel = MathF.Round(Math.Clamp(ent.Comp.WeedLevel + amount, 0, VgHydroTrayComponent.LevelMax));
    }

    public void AddToxins(Entity<VgHydroTrayComponent> ent, float amount)
    {
        var tray = ent.Comp;
        if (amount == 0)
            return;
        if (amount > 0)
        {
            tray.ToxinLevel = MathF.Round(MathF.Min(tray.ToxinLevel + amount, VgHydroTrayComponent.LevelMax), 2);
            tray.WaterLevel = MathF.Round(MathF.Max(tray.WaterLevel - amount / 2, 0), 2);
            return;
        }

        tray.ToxinLevel = MathF.Round(MathF.Max(0, tray.ToxinLevel + amount), 2);
        if (tray.Seed is { } seed && !tray.Dead && tray.ToxinLevel < 1 && !(seed.ToxinAffinity < 5))
        {
            AddHealth(ent, -_random.Next(1, 4) * Speed);
            AffectGrowth(ent, -1);
        }
    }

    /// <summary>vg13 add_planthealth(): the only place plant health changes; at 0 the plant dies.</summary>
    public void AddHealth(Entity<VgHydroTrayComponent> ent, float amount)
    {
        var tray = ent.Comp;
        if (amount == 0 || tray.Seed is not { } seed || tray.Dead)
            return;

        if (amount > 0)
        {
            tray.PlantHealth = MathF.Round(MathF.Min(tray.PlantHealth + amount, seed.Endurance));
            return;
        }

        tray.PlantHealth = MathF.Round(MathF.Max(0, tray.PlantHealth + amount));
        if (tray.PlantHealth < 1)
            Die(ent);
    }

    // ------------------------------------------------------------------ reagents (on_plant_life)

    private void ProcessReagents(Entity<VgHydroTrayComponent> ent)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out var solution) || solution.Volume <= 0)
            return;

        foreach (var reagent in solution.Contents.ToArray())
        {
            var id = reagent.Reagent.Prototype;
            _proto.TryIndex<VgPlantReagentPrototype>(id, out var plant);
            PlantLife(ent, soln.Value, id, plant);
        }
    }

    private float Amount(Entity<SolutionComponent> soln, string id) => soln.Comp.Solution.GetTotalPrototypeQuantity(id).Float();

    private void Remove(Entity<SolutionComponent> soln, string id, float amount)
    {
        if (amount > 0)
            _solutions.RemoveReagent(soln, id, FixedPoint2.New(amount));
    }

    private void PlantLife(Entity<VgHydroTrayComponent> ent, Entity<SolutionComponent> soln, string id, VgPlantReagentPrototype? plant)
    {
        var tray = ent.Comp;
        var kind = plant?.Kind ?? VgPlantReagentKind.Basic;
        switch (kind)
        {
            case VgPlantReagentKind.Mutagen:
            {
                var amount = Amount(soln, id);
                if (amount >= 1)
                {
                    if (_random.Prob(0.3f))
                    {
                        Mutate(ent, plant!.Gene, plant.ChemicalOnly ? VgMutation.Chemical : null);
                        if (plant.AlwaysUse || _random.Prob(0.5f))
                            Remove(soln, id, 1);
                    }
                }
                else
                    Remove(soln, id, amount);

                return;
            }
            case VgPlantReagentKind.Radium:
                AddToxins(ent, 2);
                if (Amount(soln, id) > 0 && _random.Prob(0.3f))
                {
                    Mutate(ent, VgPlantGene.Morphology);
                    if (_random.Prob(0.5f))
                        Remove(soln, id, 1);
                }

                return;
            case VgPlantReagentKind.Diethylamine:
            {
                Remove(soln, id, 0.1f);
                if (Amount(soln, id) <= 0)
                    return;
                AddNutrient(ent, plant!.Nutrition);
                AddHealth(ent, plant.Health);
                if (_random.Prob(0.1f))
                    AddPests(ent, -1);
                if (tray.Seed is not { } seed || tray.Dead)
                    return;
                if (_random.Prob(0.2f))
                    AffectGrowth(ent, 1);
                if (seed.Immutable != 0)
                    return;
                if (_random.Prob(Unmix(seed.Lifespan, 15, 125) * 0.2f))
                {
                    CheckForDivergence(ent, true);
                    tray.Seed!.Lifespan++;
                }

                if (_random.Prob(Unmix(tray.Seed!.Lifespan, 15, 125) * 0.2f))
                {
                    CheckForDivergence(ent, true);
                    tray.Seed!.Endurance++;
                }

                return;
            }
            case VgPlantReagentKind.Left4Zed:
                AddNutrient(ent, plant!.Nutrition);
                if (Amount(soln, id) >= 1)
                {
                    foreach (var gene in Enum.GetValues<VgPlantGene>())
                    {
                        if (_random.Prob(0.01f))
                            Mutate(ent, gene);
                    }

                    if (_random.Prob(0.05f))
                        Remove(soln, id, 1);
                }

                return;
            case VgPlantReagentKind.RobustHarvest:
            {
                Remove(soln, id, 0.1f);
                if (Amount(soln, id) <= 0)
                    return;
                AddNutrient(ent, plant!.Nutrition);
                if (_random.Prob(0.03f))
                    AddWeeds(ent, plant.Weeds);
                if (tray.Seed is not { } seed || tray.Dead)
                    return;
                if (_random.Prob(0.03f))
                    AddPests(ent, plant.Pests);
                if (seed.Immutable == 0 && _random.Prob(Unmix(seed.Potency, 15, 150) * 0.35f))
                {
                    CheckForDivergence(ent, true);
                    tray.Seed!.Potency++;
                }

                return;
            }
        }

        // vg13 /datum/reagent/on_plant_life(): a unit a tick, and its levels.
        Remove(soln, id, 1);
        if (plant != null)
        {
            AddNutrient(ent, plant.Nutrition, id == "Blood");
            AddWater(ent, plant.Watering);
            AddPests(ent, plant.Pests);
            AddWeeds(ent, plant.Weeds);
            AddToxins(ent, plant.Toxins);
            AddHealth(ent, plant.Health);
        }

        switch (kind)
        {
            case VgPlantReagentKind.PlantBGone:
                if (tray.Seed != null)
                    Die(ent);
                break;
            case VgPlantReagentKind.Clonexadone:
                if (tray.Seed is { } seed && !tray.Dead)
                {
                    float deviation;
                    if (tray.Age > seed.Maturation)
                        deviation = MathF.Max(seed.Maturation - 1, tray.Age - _random.Next(7, 11));
                    else
                        deviation = seed.Maturation / seed.GrowthStages;
                    tray.Age -= deviation;
                    tray.SkipAging++;
                    tray.ForceUpdate = true;
                    if (_random.Prob(0.25f))
                        Mutate(ent, VgPlantGene.Ecophysiology);
                }

                break;
        }
    }

    /// <summary>vg13 unmix(): where a value sits between two bounds, 1 at the lower and 0 at the upper.</summary>
    private static float Unmix(float value, float lower, float upper)
    {
        return Math.Clamp((upper - value) / (upper - lower), 0f, 1f);
    }

    // ------------------------------------------------------------------ the plant

    public void Die(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        tray.Dead = true;
        tray.Harvest = 0;
        tray.ImproperLight = false;
        tray.ImproperKpa = false;
        tray.ImproperHeat = false;
        AddWeeds(ent, 10 * Speed);
        tray.PestLevel = 0;
        CheckLight(ent);
        UpdateAppearance(ent);
    }

    public void RemovePlant(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        tray.PestLevel = 0;
        tray.Seed = null;
        tray.SeedProto = null;
        tray.Dead = false;
        tray.Age = 0;
        tray.GrowthLevel = 0;
        tray.Sampled = false;
        tray.Harvest = 0;
        tray.ImproperLight = false;
        tray.ImproperKpa = false;
        tray.ImproperHeat = false;
        CheckLight(ent);
        UpdateAppearance(ent);
    }

    /// <summary>Puts a line in the tray (planting, weeds, pollen, a species mutation).</summary>
    public void Plant(Entity<VgHydroTrayComponent> ent, VgSeedData seed, ProtoId<VgSeedPrototype>? proto)
    {
        var tray = ent.Comp;
        tray.Seed = seed.Clone();
        tray.SeedProto = proto;
        tray.Dead = false;
        tray.Age = 1;
        if (seed.Hematophage)
            AddNutrient(ent, -50);
        AddHealth(ent, seed.Endurance);
        tray.NextCycle = _timing.CurTime + tray.CycleDelay;
        CheckLight(ent);
        UpdateAppearance(ent, advance: true);
    }

    private void WeedInvasion(Entity<VgHydroTrayComponent> ent)
    {
        if (ent.Comp.Seed != null)
            RemovePlant(ent);

        var pick = _random.Pick(Weeds);
        if (!_proto.TryIndex(pick, out var weed))
            return;

        Plant(ent, weed.Seed, pick);
        ent.Comp.Age = 0;
        ent.Comp.WeedLevel = 0;
        _vgPopup.Visible(ent, VgChatFormat.Wrap("vg-tray-overtaken", ("tray", Prototype(ent)?.Name ?? Name(ent)), ("plant", weed.Seed.DisplayName)), null, null);
    }

    /// <summary>
    ///     vg13 check_for_divergence(): before a roundstart line in a tray changes, it becomes this tray's own line,
    ///     "mutant" (or "modified") whatever.
    /// </summary>
    public void CheckForDivergence(Entity<VgHydroTrayComponent> ent, bool modified = false)
    {
        var tray = ent.Comp;
        if (tray.Seed is not { } seed || seed.Immutable > 0)
            return;
        if (tray.SeedProto == null && !seed.Roundstart && seed.Uid == 0)
            return; // already this tray's own, unharvested line

        tray.Seed = Diverge(seed, modified ? 1 : 0);
        tray.SeedProto = null;
    }

    /// <summary>vg13 seed.diverge(): a copy as a new, unnumbered line.</summary>
    public static VgSeedData Diverge(VgSeedData seed, int modified)
    {
        var copy = seed.Clone();
        copy.Name = "new line";
        copy.Uid = 0;
        copy.Roundstart = false;
        if (modified != -1 && seed.Roundstart)
        {
            var prefix = modified != 0 ? "modified" : "mutant";
            copy.SeedName = $"{prefix} {seed.SeedName}";
            copy.DisplayName = $"{prefix} {seed.DisplayName}";
        }

        return copy;
    }

    /// <summary>vg13 add_newline_to_controller(): a line gets its variety number the first time something of it leaves the tray.</summary>
    public void RegisterLine(VgSeedData seed)
    {
        if (seed.Roundstart || seed.Uid != 0)
            return;
        seed.Uid = ++_lastUid;
        seed.Name = seed.Uid.ToString();
    }

    /// <summary>vg13 seed.update_product().</summary>
    private static void UpdateProduct(VgSeedData seed, int level)
    {
        if (level > seed.ProductsPerMaturationLevel.Count || level <= 0)
        {
            seed.ProduceState = "produce";
            return;
        }

        seed.Products = new(seed.ProductsPerMaturationLevel[level - 1]);
        seed.ProduceState = level > 1 ? $"produce-{level}" : "produce";
    }

    // ------------------------------------------------------------------ the lid's air

    private void SealAir(Entity<VgHydroTrayComponent> ent)
    {
        var tile = _atmos.GetContainingMixture(ent.Owner, ignoreExposed: true, excite: true);
        var air = new GasMixture(ent.Comp.Volume) { Temperature = tile?.Temperature ?? Atmospherics.T20C };
        if (tile is { TotalMoles: > 0 } && tile.Volume > 0)
            _atmos.Merge(air, tile.RemoveRatio(ent.Comp.Volume / tile.Volume));
        ent.Comp.Air = air;
    }

    private void ReleaseAir(Entity<VgHydroTrayComponent> ent)
    {
        var tile = _atmos.GetContainingMixture(ent.Owner, ignoreExposed: true, excite: true);
        if (ent.Comp.Air is { } sealedAir && tile != null)
            _atmos.Merge(tile, sealedAir);
        ent.Comp.Air = null;
    }

    /// <summary>A gas tank in the tray keeps the sealed air at one atmosphere.</summary>
    private void TopUpAir(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        if (!tray.LidClosed || tray.Air is not { } air)
            return;
        if (_itemSlots.GetItemOrNull(ent.Owner, tray.TankSlotId) is not { } tankUid || !TryComp<Shared.Atmos.Components.GasTankComponent>(tankUid, out var tank))
            return;

        var temperature = air.Temperature > 0 ? air.Temperature : Atmospherics.T20C;
        var missing = (tray.TargetPressure - air.Pressure) * air.Volume / (Atmospherics.R * temperature);
        if (missing > 0.01f)
            _atmos.Merge(air, _gasTank.RemoveAir((tankUid, tank), missing));
    }

    // ------------------------------------------------------------------ update_icon() and update_name()

    /// <param name="advance">
    ///     Whether the drawn growth stage may move on (vg13 steps growth_level once per icon update, which comes after
    ///     each cycle).
    /// </param>
    public void UpdateAppearance(Entity<VgHydroTrayComponent> ent, bool advance = false)
    {
        var tray = ent.Comp;
        var powered = Powered(ent);
        var v = new VgHydroTrayVisuals { Powered = powered };
        const float max = VgHydroTrayComponent.LevelMax;

        var toxins = FullLevel(ent, tray.ToxinLevel, p => p.Toxins);
        v.ToxinAlpha = (byte) Math.Clamp(toxins * 2.55f, 0, 255);
        var water = FullLevel(ent, tray.WaterLevel, p => p.Watering);
        if (!tray.IsSoil && water > 0)
            v.Water = Math.Clamp(1 + (int) MathF.Round(water / (max / 4)), 1, 4);

        string? state = null;
        if (tray.Seed is { } seed)
        {
            if (tray.Dead)
                state = "dead";
            else if (tray.Harvest > 0)
                state = tray.Harvest > 1 ? $"harvest-{tray.Harvest}" : "harvest";
            else
            {
                if (tray.Age < seed.Maturation)
                {
                    var stage = Math.Clamp(1 + (int) MathF.Round(tray.Age * seed.GrowthStages / MathF.Max(seed.Maturation, 0.01f)), 1, seed.GrowthStages);
                    if (advance && stage > tray.GrowthLevel)
                    {
                        tray.GrowthLevel++;
                        if (stage > tray.GrowthLevel + 1)
                            tray.GrowthLevel++;
                    }

                    // vg13 sets this in every update_icon(), planting's included: an unripe plant can't be ready
                    // until it's mature.
                    tray.LastProduce = tray.Age;
                }
                else if (advance && seed.GrowthStages > tray.GrowthLevel)
                    tray.GrowthLevel++;

                state = $"stage-{Math.Max(1, tray.GrowthLevel)}";
            }

            if (seed.Constrained && tray.LidClosed)
                state += "-constrained";
            v.PlantRsi = seed.PlantRsi.ToString();
            v.PlantState = state;
            if (!tray.IsSoil && seed.VisibleRoots)
                v.RootsState = "roots-" + state;

            if (tray.DrawWarnings && powered && FullLevel(ent, tray.PlantHealth, p => p.Health) <= seed.Endurance / 2)
                v.Alerts |= VgTrayAlerts.LowHealth;
        }

        if (tray.DrawWarnings && powered)
        {
            if (FullLevel(ent, tray.NutrientLevel, p => p.Nutrition) <= max / 5)
                v.Alerts |= VgTrayAlerts.LowNutrient;
            if (FullLevel(ent, tray.WeedLevel, p => p.Weeds) >= max / 2 || FullLevel(ent, tray.PestLevel, p => p.Pests) >= max / 2 ||
                tray.ImproperHeat || tray.ImproperLight || tray.ImproperKpa || tray.MissingGas > 0)
                v.Alerts |= VgTrayAlerts.Alert;
            if (water <= max / 5 && toxins <= max / 5)
                v.Alerts |= VgTrayAlerts.LowWater;
            if (tray.Seed is { } s)
            {
                if (s.ToxinAffinity < 5)
                {
                    if (water <= max / 5)
                        v.Alerts |= VgTrayAlerts.LowWater;
                }
                else if (s.ToxinAffinity <= 7)
                {
                    if (water < max / 5 || toxins < max / 5)
                        v.Alerts |= VgTrayAlerts.LowWater;
                }
                else if (toxins < max / 5)
                    v.Alerts |= VgTrayAlerts.LowWater;

                if (tray.Harvest > 0)
                    v.Alerts |= VgTrayAlerts.Harvest;
            }
        }

        if (!tray.Visuals.Same(v))
        {
            tray.Visuals = v;
            Dirty(ent);
        }

        UpdateName(ent);
    }

    /// <summary>vg13 get_full_*level(): the level plus what the reagents in the tray will add.</summary>
    private float FullLevel(Entity<VgHydroTrayComponent> ent, float level, Func<VgPlantReagentPrototype, float> per)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution))
            return level;
        foreach (var reagent in solution.Contents)
        {
            if (_proto.TryIndex<VgPlantReagentPrototype>(reagent.Reagent.Prototype, out var plant))
                level += per(plant) * reagent.Quantity.Float();
        }

        return level;
    }

    private void UpdateName(Entity<VgHydroTrayComponent> ent)
    {
        var name = ent.Comp.Seed?.DisplayName ?? Prototype(ent)?.Name ?? Name(ent);
        if (!string.IsNullOrEmpty(ent.Comp.Label))
            name += $" ({ent.Comp.Label})";
        if (name != Name(ent))
            _meta.SetEntityName(ent, name);
    }
}
