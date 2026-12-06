using Content.Server._VG.Chemistry.Machines;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.SeedStorage;
using Content.Shared._VG.Cloning;
using Content.Shared._VG.Farm;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Kitchen.SmartFridge;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Medical;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Machines;

/// <summary>
///     The vg13 machines' RefreshParts(): each works its numbers out from its parts' ratings. <c>initial()</c> is the
///     value in the machine's prototype, so mapped and built machines keep their own starting values.
/// </summary>
public sealed class VgMachineUpgradesSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VgMachinePartsSystem _parts = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    public override void Initialize()
    {
        base.Initialize();
        // Kitchen.
        SubscribeLocalEvent<VgMicrowaveComponent, VgRefreshPartsEvent>(OnMicrowave);
        SubscribeLocalEvent<VgProcessorComponent, VgRefreshPartsEvent>(OnProcessor);
        SubscribeLocalEvent<VgSmartFridgeComponent, VgRefreshPartsEvent>(OnSmartFridge);
        SubscribeLocalEvent<VgCookingMachineComponent, VgRefreshPartsEvent>(OnCookingMachine);
        SubscribeLocalEvent<VgOvenComponent, VgRefreshPartsEvent>(OnOven);
        SubscribeLocalEvent<VgGrinderComponent, VgRefreshPartsEvent>(OnGrinder);
        // Botany and ranching.
        SubscribeLocalEvent<VgEggIncubatorComponent, VgRefreshPartsEvent>(OnIncubator);
        SubscribeLocalEvent<VgHydroTrayComponent, VgRefreshPartsEvent>(OnHydroTray);
        SubscribeLocalEvent<VgSeedStorageComponent, VgRefreshPartsEvent>(OnSeedExtractor);
        SubscribeLocalEvent<VgGeneMachineComponent, VgRefreshPartsEvent>(OnGeneMachine);
        SubscribeLocalEvent<VgBiogeneratorComponent, VgRefreshPartsEvent>(OnBiogenerator);
        // Medical and chemistry.
        SubscribeLocalEvent<VgSleeperComponent, VgRefreshPartsEvent>(OnSleeper);
        SubscribeLocalEvent<VgBodyScannerComponent, VgRefreshPartsEvent>(OnBodyScanner);
        SubscribeLocalEvent<VgChemDispenserComponent, VgRefreshPartsEvent>(OnChemDispenser);
        SubscribeLocalEvent<VgChemMasterComponent, VgRefreshPartsEvent>(OnChemMaster);
        SubscribeLocalEvent<VgChemTemperComponent, VgRefreshPartsEvent>(OnChemTemper);
        SubscribeLocalEvent<VgCloningPodComponent, VgRefreshPartsEvent>(OnCloningPod);
        SubscribeLocalEvent<VgDnaScannerComponent, VgRefreshPartsEvent>(OnDnaScanner);
    }

    /// <summary>vg13 initial(): the component as the machine's prototype has it.</summary>
    private T Initial<T>(EntityUid uid, T current) where T : Component, new()
    {
        if (MetaData(uid).EntityPrototype is { } proto && proto.TryGetComponent<T>(out var comp, EntityManager.ComponentFactory))
            return comp;
        return new T();
    }

    /// <summary>BYOND round(): halves go up.</summary>
    private static int Round(float x) => (int) MathF.Floor(x + 0.5f);

    private int Sum(EntityUid uid, VgPartKind kind) => _parts.Sum(uid, kind);
    private int Above(EntityUid uid, VgPartKind kind) => _parts.SumAboveBasic(uid, kind);

    /// <summary>microwave.dm: lasers speed it up by half a tier each, scanning modules add scanning power.</summary>
    private void OnMicrowave(Entity<VgMicrowaveComponent> ent, ref VgRefreshPartsEvent args)
    {
        var initial = Initial(ent, ent.Comp);
        ent.Comp.SpeedMultiplier = initial.SpeedMultiplier + Above(ent, VgPartKind.MicroLaser) * 0.5f;
        ent.Comp.ScanningPower = initial.ScanningPower + Above(ent, VgPartKind.ScanningModule);
        Dirty(ent);
    }

    /// <summary>processor.dm: time_coeff = 2 / manipulators, content_limit = 3 * scanning modules.</summary>
    private void OnProcessor(Entity<VgProcessorComponent> ent, ref VgRefreshPartsEvent args)
    {
        ent.Comp.TimeCoeff = 2f / Math.Max(1, Sum(ent, VgPartKind.Manipulator));
        ent.Comp.ContentLimit = 3 * Sum(ent, VgPartKind.ScanningModule);
    }

    /// <summary>smartfridge.dm: a capacity (where it has one) times its matter bins' ratings.</summary>
    private void OnSmartFridge(Entity<VgSmartFridgeComponent> ent, ref VgRefreshPartsEvent args)
    {
        if (Initial(ent, ent.Comp).MaxContained is not { } initial)
            return;
        ent.Comp.MaxContained = initial * Sum(ent, VgPartKind.MatterBin);
        Dirty(ent);
    }

    /// <summary>cooking_machines.dm: 2.5 s off the cook time per laser tier above basic.</summary>
    private void OnCookingMachine(Entity<VgCookingMachineComponent> ent, ref VgRefreshPartsEvent args)
    {
        var initial = Initial(ent, ent.Comp).CookTime;
        ent.Comp.CookTime = initial - TimeSpan.FromSeconds(2.5 * Above(ent, VgPartKind.MicroLaser));
        if (ent.Comp.CookTime < TimeSpan.FromSeconds(1))
            ent.Comp.CookTime = TimeSpan.FromSeconds(1);
    }

    /// <summary>
    ///     cooking_machines.dm oven: capacitors cut its power draw (which is also what it heats with), lasers make its
    ///     element hotter.
    /// </summary>
    private void OnOven(Entity<VgOvenComponent> ent, ref VgRefreshPartsEvent args)
    {
        var initial = Initial(ent, ent.Comp);
        var t = 1 + Above(ent, VgPartKind.Capacitor);
        ent.Comp.ActiveLoad = initial.ActiveLoad / t;
        ent.Comp.HeatPerTick = initial.HeatPerTick / t;
        var lasers = 1 + Above(ent, VgPartKind.MicroLaser);
        ent.Comp.SourceTemperature = initial.SourceTemperature + (lasers > 1 ? lasers * 10 : 0);
    }

    /// <summary>reagentgrinder.dm: 5 more w_class per matter bin tier above basic.</summary>
    private void OnGrinder(Entity<VgGrinderComponent> ent, ref VgRefreshPartsEvent args)
    {
        ent.Comp.MaxCombinedWClass = Initial(ent, ent.Comp).MaxCombinedWClass + Above(ent, VgPartKind.MatterBin) * 5;
    }

    /// <summary>eggincubator.dm: limit = matter bins' ratings, speed_bonus = round(capacitor tiers above basic / 2).</summary>
    private void OnIncubator(Entity<VgEggIncubatorComponent> ent, ref VgRefreshPartsEvent args)
    {
        ent.Comp.Limit = Math.Max(1, Sum(ent, VgPartKind.MatterBin));
        ent.Comp.SpeedBonus = Round(Above(ent, VgPartKind.Capacitor) / 2f);
    }

    /// <summary>hydro_tray.dm: weed_coefficient = WEEDLEVEL_MAX / matter bins / 5; light range = capacitors.</summary>
    private void OnHydroTray(Entity<VgHydroTrayComponent> ent, ref VgRefreshPartsEvent args)
    {
        ent.Comp.WeedCoefficient = 100f / Math.Max(1, Sum(ent, VgPartKind.MatterBin)) / 5f;
        ent.Comp.InternalLightRange = Sum(ent, VgPartKind.Capacitor);
        Dirty(ent);
    }

    /// <summary>seed_extractor.dm: min_seeds = 1 + half a seed per manipulator tier above basic.</summary>
    private void OnSeedExtractor(Entity<VgSeedStorageComponent> ent, ref VgRefreshPartsEvent args)
    {
        if (_parts.Count(ent, VgPartKind.Manipulator) == 0)
            return;
        ent.Comp.MinSeeds = 1 + (int) (Above(ent, VgPartKind.Manipulator) * 0.5f);
        Dirty(ent);
    }

    /// <summary>seed_machines.dm: time_coeff = the manipulators' ratings.</summary>
    private void OnGeneMachine(Entity<VgGeneMachineComponent> ent, ref VgRefreshPartsEvent args)
    {
        ent.Comp.TimeCoeff = Math.Max(1, Sum(ent, VgPartKind.Manipulator));
    }

    /// <summary>biogenerator.dm: speed_coefficient = 2 / manipulators, biomass_coefficient = 3 * lasers.</summary>
    private void OnBiogenerator(Entity<VgBiogeneratorComponent> ent, ref VgRefreshPartsEvent args)
    {
        ent.Comp.SpeedCoefficient = 2f / Math.Max(1, Sum(ent, VgPartKind.Manipulator));
        ent.Comp.BiomassCoefficient = 3 * Sum(ent, VgPartKind.MicroLaser);
    }

    /// <summary>Sleeper.dm: T = the scanning module's and manipulators' ratings.</summary>
    private void OnSleeper(Entity<VgSleeperComponent> ent, ref VgRefreshPartsEvent args)
    {
        ent.Comp.Tier = Sum(ent, VgPartKind.ScanningModule) + Sum(ent, VgPartKind.Manipulator);
        Dirty(ent);
    }

    /// <summary>adv_med.dm: scanning = round(all parts' ratings / 3).</summary>
    private void OnBodyScanner(Entity<VgBodyScannerComponent> ent, ref VgRefreshPartsEvent args)
    {
        var total = 0;
        foreach (var part in _parts.Parts(ent))
            total += part.Comp.Rating;
        ent.Comp.Scanning = Round(total / 3f);
        Dirty(ent);
    }

    /// <summary>
    ///     chem_dispenser.dm: 12.5 more max energy per manipulator tier above basic, half a point more recharge per
    ///     laser tier above basic, and with every part at tier 4 its upgrade reagents.
    /// </summary>
    private void OnChemDispenser(Entity<VgChemDispenserComponent> ent, ref VgRefreshPartsEvent args)
    {
        var initial = Initial(ent, ent.Comp);
        ent.Comp.MaxEnergy = initial.MaxEnergy + Above(ent, VgPartKind.Manipulator) * 50f / 4f;
        ent.Comp.RechargeRate = initial.RechargeRate + Above(ent, VgPartKind.MicroLaser) / 2f;

        var ratings = Sum(ent, VgPartKind.Manipulator) + Sum(ent, VgPartKind.MicroLaser) + Sum(ent, VgPartKind.ScanningModule);
        var reagents = new List<ProtoId<Content.Shared.Chemistry.Reagent.ReagentPrototype>>(initial.Reagents);
        if (ratings >= 28)
        {
            foreach (var reagent in ent.Comp.UpgradeReagents)
            {
                if (!reagents.Contains(reagent))
                    reagents.Add(reagent);
            }
        }
        // vg13 New() sortList()s dispensable_reagents; update_chem_list() appends the upgrades after.
        reagents.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        ent.Comp.Reagents = reagents;
    }

    /// <summary>chem_master.dm: lasers make bigger bottles (more for the CondiMaster), manipulators more and bigger pills.</summary>
    private void OnChemMaster(Entity<VgChemMasterComponent> ent, ref VgRefreshPartsEvent args)
    {
        var initial = Initial(ent, ent.Comp);
        var lasers = Above(ent, VgPartKind.MicroLaser);
        var manips = Above(ent, VgPartKind.Manipulator);
        ent.Comp.MaxBottleSize = initial.MaxBottleSize + lasers * (ent.Comp.Condi ? 12.5f : 5f);
        ent.Comp.MaxPillCount = initial.MaxPillCount + manips * 5;
        ent.Comp.MaxPillSize = initial.MaxPillSize + manips * 25;
    }

    /// <summary>chemHandC.dm: the heater's lasers (the cooler's scanning modules) multiply the energy it moves.</summary>
    private void OnChemTemper(Entity<VgChemTemperComponent> ent, ref VgRefreshPartsEvent args)
    {
        var initial = Initial(ent, ent.Comp).Energy;
        var kind = initial >= 0 ? VgPartKind.MicroLaser : VgPartKind.ScanningModule;
        var t = Sum(ent, kind);
        if (t > 0)
            ent.Comp.Energy = initial * t;
    }
    /// <summary>
    ///     cloning.dm: time_coeff and resource_efficiency are half the scanning modules' and manipulators' ratings, and
    ///     with all four at tier 4 (16) it's the Advanced Cloning Pod.
    /// </summary>
    private void OnCloningPod(Entity<VgCloningPodComponent> ent, ref VgRefreshPartsEvent args)
    {
        var scanning = Sum(ent, VgPartKind.ScanningModule);
        var manipulators = Sum(ent, VgPartKind.Manipulator);
        ent.Comp.TimeCoeff = scanning / 2f;
        ent.Comp.ResourceEfficiency = manipulators / 2f;
        ent.Comp.Upgraded = scanning + manipulators >= 16;

        if (MetaData(ent).EntityPrototype is { } proto)
        {
            _meta.SetEntityName(ent, ent.Comp.Upgraded ? Loc.GetString("vg-cloning-pod-advanced-name") : proto.Name);
            _meta.SetEntityDescription(ent, ent.Comp.Upgraded ? Loc.GetString("vg-cloning-pod-advanced-desc") : proto.Description);
        }
    }

    /// <summary>dna_modifier.dm: 1.5 s off the injector cooldown for every tier above basic, console screens aside.</summary>
    private void OnDnaScanner(Entity<VgDnaScannerComponent> ent, ref VgRefreshPartsEvent args)
    {
        var efficiency = 0;
        foreach (var part in _parts.Parts(ent))
        {
            if (part.Comp.Kind != VgPartKind.ConsoleScreen)
                efficiency += part.Comp.Rating - 1;
        }

        var initial = Initial(ent, ent.Comp).InjectorCooldown;
        ent.Comp.InjectorCooldown = initial - TimeSpan.FromSeconds(1.5 * efficiency);
        Dirty(ent);
    }
}
