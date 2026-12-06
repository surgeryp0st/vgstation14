using System.Globalization;
using System.Linq;
using System.Text;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>vg13 plant analyzer afterattack(), attack_self() and print_report().</summary>
public sealed class VgPlantAnalyzerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgGrownSystem _grown = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPlantAnalyzerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgPlantAnalyzerComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgPlantAnalyzerComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<VgPlantAnalyzerComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgPlantAnalyzerComponent, VgNanoActionEvent>(OnNanoAction);
    }

    private void OnNanoAction(Entity<VgPlantAnalyzerComponent> ent, ref VgNanoActionEvent args)
    {
        switch (args.Action)
        {
            case "print":
                Print(ent, args.Actor);
                break;
            case "clear":
                ent.Comp.LastData = null;
                ent.Comp.LastScan = null;
                _ui.CloseUi(ent.Owner, VgNanoUiKey.Key);
                break;
        }
    }

    private void OnAfterInteract(Entity<VgPlantAnalyzerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        VgSeedData? seed = null;
        Solution? reagents = null;
        var tray = false;
        if (TryComp<VgGrownComponent>(target, out var grown))
        {
            seed = _grown.GetSeed(grown);
            _solutions.TryGetSolution(target, VgGrownSystem.Solution, out _, out reagents);
        }
        else if (TryComp<VgSeedPacketComponent>(target, out var packet))
        {
            seed = _grown.GetSeed(packet);
        }
        else if (TryComp<VgHydroTrayComponent>(target, out var hydro))
        {
            seed = hydro.Seed;
            tray = true;
            _solutions.TryGetSolution(target, hydro.Solution, out _, out reagents);
        }
        else
        {
            return;
        }

        args.Handled = true;
        var user = args.User;
        if (seed == null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-plant-analyzer-nothing", ("analyzer", ent.Owner), ("target", target)), null, PopupType.SmallCaution);
            return;
        }

        ent.Comp.FormTitle = $"{seed.SeedName} (#{seed.Uid})";
        if (_container.TryGetContainingContainer(ent.Owner, out var holder) && holder.Owner == user)
            _vgPopup.Visible(user, Loc.GetString("vg-plant-analyzer-scan", ("user", user), ("target", target)), null, null, PopupType.Small);

        ent.Comp.LastData = Report(seed, reagents, tray, ent.Comp.FormTitle);
        ent.Comp.LastScan = new VgPlantScan
        {
            Title = ent.Comp.FormTitle,
            Seed = seed.Clone(),
            Contents = reagents?.Contents.ToList(),
            ShowProduces = reagents == null || tray,
            Tray = tray && TryComp<VgHydroTrayComponent>(target, out var scanned) ? TrayScan(scanned) : null,
        };
        Show(ent, user);
    }

    private void OnUseInHand(Entity<VgPlantAnalyzerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (ent.Comp.LastData == null)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-plant-analyzer-no-data", ("analyzer", ent.Owner)), null, PopupType.Small);
            return;
        }

        Show(ent, args.User);
    }

    private void OnVerbs(Entity<VgPlantAnalyzerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;
        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-plant-analyzer-print-verb"),
            Act = () => Print(ent, user),
        });
    }

    private void Show(Entity<VgPlantAnalyzerComponent> ent, EntityUid user)
    {
        _nano.Open(ent, user);
        _nano.Update(ent);
    }

    /// <summary>vg13 print_report(): a paper of the last scan, every 4 seconds at most.</summary>
    public void Print(Entity<VgPlantAnalyzerComponent> ent, EntityUid user)
    {
        if (ent.Comp.LastData == null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-plant-analyzer-nothing-to-print", ("analyzer", ent.Owner)), null, PopupType.SmallCaution);
            return;
        }

        if (_timing.CurTime < ent.Comp.LastPrint + ent.Comp.PrintDelay)
        {
            _vgPopup.Self(user, Loc.GetString("vg-plant-analyzer-not-ready", ("analyzer", ent.Owner)), null, PopupType.SmallCaution);
            return;
        }

        ent.Comp.LastPrint = _timing.CurTime;
        var paper = Spawn("Paper", Transform(ent).Coordinates);
        _paper.SetContent(paper, VgHtml.ToMarkup(ent.Comp.LastData));
        _meta.SetEntityName(paper, $"paper - {ent.Comp.FormTitle}");
        _hands.TryPickupAnyHand(user, paper);
        _vgPopup.Visible(ent, Loc.GetString("vg-plant-analyzer-printed", ("analyzer", ent.Owner)), null, null, PopupType.Small);
    }

    private static VgTrayScan TrayScan(VgHydroTrayComponent tray) => new()
    {
        Water = tray.WaterLevel,
        Nutrient = tray.NutrientLevel,
        Toxin = tray.ToxinLevel,
        Pest = tray.PestLevel,
        Weed = tray.WeedLevel,
        Health = tray.PlantHealth,
        Age = tray.Age,
        Dead = tray.Dead,
        Harvest = tray.Harvest,
        ImproperLight = tray.ImproperLight,
        ImproperKpa = tray.ImproperKpa,
        ImproperHeat = tray.ImproperHeat,
        MissingGas = tray.MissingGas,
        Hematophage = tray.Seed?.Hematophage ?? false,
    };

    private static string Num(float f) => MathF.Round(f, 2).ToString(CultureInfo.InvariantCulture);

    private string ReagentName(string id) =>
        _proto.TryIndex<ReagentPrototype>(id, out var proto) ? proto.LocalizedName : id;

    /// <summary>vg13 afterattack()'s report.</summary>
    public string Report(VgSeedData seed, Solution? reagents, bool tray, string title)
    {
        var d = new StringBuilder();
        string L(string key, params (string, object)[] args) => Loc.GetString(key, args);

        d.Append($"<h3>{VgHtml.Escape(L("vg-plant-analyzer-title", ("title", title)))}</h3>");
        d.Append($"<h2>{L("vg-plant-analyzer-general")}</h2>");
        void Row(string key, float value) => d.Append($"<b>{L(key)}</b> {Num(value)}<br>");
        Row("vg-plant-analyzer-endurance", seed.Endurance);
        Row("vg-plant-analyzer-yield", seed.Yield);
        Row("vg-plant-analyzer-lifespan", seed.Lifespan);
        Row("vg-plant-analyzer-maturation", seed.Maturation);
        Row("vg-plant-analyzer-production", seed.Production);
        Row("vg-plant-analyzer-potency", seed.Potency);

        d.Append($"<h2>{L("vg-plant-analyzer-reagent-data")}</h2>");
        if (reagents == null || tray)
        {
            d.Append(L("vg-plant-analyzer-will-produce"));
            foreach (var chem in seed.Chems)
                d.Append($"<br>- {VgHtml.Escape(ReagentName(chem.Reagent.Id))}");
            d.Append("<br>");
        }

        if (reagents is { Contents.Count: > 0 })
        {
            d.Append(L("vg-plant-analyzer-contains"));
            foreach (var r in reagents.Contents)
                d.Append($"<br>- {VgHtml.Escape(ReagentName(r.Reagent.Prototype))}, {L("vg-plant-analyzer-units", ("units", r.Quantity))}");
        }

        d.Append($"<h2>{L("vg-plant-analyzer-other")}</h2>");
        void Line(string key, params (string, object)[] args) => d.Append(L(key, args)).Append("<br>");

        if (seed.HarvestRepeat > 0)
        {
            Line("vg-plant-analyzer-repeat");
            if (seed.HarvestRepeat > 1)
                Line("vg-plant-analyzer-auto-harvest");
        }

        if (seed.Immutable == -1)
            Line("vg-plant-analyzer-mutable");
        else if (seed.Immutable > 0)
            Line("vg-plant-analyzer-immutable");
        if (seed.Mutants.Count > 0)
            Line("vg-plant-analyzer-mutants");
        if (seed.Products.Count > 0)
            Line("vg-plant-analyzer-products", ("count", seed.Products.Count));

        if (seed.NutrientConsumption == 0)
            Line("vg-plant-analyzer-no-nutrients");
        else
            Line("vg-plant-analyzer-nutrients", ("amount", Num(seed.NutrientConsumption)));

        if (seed.FluidConsumption == 0)
            Line("vg-plant-analyzer-no-fluids");
        else if (seed.ToxinAffinity < 5)
            Line("vg-plant-analyzer-water", ("amount", Num(seed.FluidConsumption)));
        else if (seed.ToxinAffinity > 7)
            Line("vg-plant-analyzer-toxins", ("amount", Num(seed.FluidConsumption)));
        else
            Line("vg-plant-analyzer-both", ("amount", Num(seed.FluidConsumption * 0.5f)));

        Line("vg-plant-analyzer-heat", ("ideal", Num(seed.IdealHeat)), ("tolerance", Num(seed.HeatTolerance)));
        Line("vg-plant-analyzer-pressure", ("low", Num(seed.LowKpaTolerance)), ("high", Num(seed.HighKpaTolerance)));
        Line("vg-plant-analyzer-light", ("ideal", Num(seed.IdealLight)), ("tolerance", Num(seed.LightTolerance)));

        var affinity = seed.ToxinAffinity < 5 ? "low" : seed.ToxinAffinity > 7 ? "high" : "mid";
        Line($"vg-plant-analyzer-affinity-{affinity}", ("affinity", Num(seed.ToxinAffinity)));
        Line($"vg-plant-analyzer-pests-{Sensitivity(seed.PestTolerance)}", ("tolerance", Num(seed.PestTolerance)));
        Line($"vg-plant-analyzer-weeds-{Sensitivity(seed.WeedTolerance)}", ("tolerance", Num(seed.WeedTolerance)));

        foreach (var (gas, moles) in seed.ConsumeGasses)
            Line("vg-plant-analyzer-consume-gas", ("moles", Num(moles)), ("gas", gas.ToString().ToLowerInvariant()));
        if (seed.GasAbsorb)
            Line("vg-plant-analyzer-gas-absorb");
        foreach (var (gas, moles) in seed.ExudeGasses)
        {
            var amount = MathF.Max(1, MathF.Round(moles * MathF.Round(seed.Potency) / seed.ExudeGasses.Count));
            Line("vg-plant-analyzer-exude-gas", ("moles", Num(amount)), ("gas", gas.ToString().ToLowerInvariant()));
        }

        if (seed.Spread == 1)
            Line("vg-plant-analyzer-creep");
        else if (seed.Spread == 2)
            Line("vg-plant-analyzer-vine");
        if (seed.Hematophage)
            Line("vg-plant-analyzer-hematophage");
        if (seed.Voracious == 1)
            Line("vg-plant-analyzer-omnivorous");
        else if (seed.Voracious == 2)
            Line("vg-plant-analyzer-carnivorous");
        if (seed.AlterTemp != 0)
            Line("vg-plant-analyzer-alter-temp");
        if (seed.Ligneous)
            Line("vg-plant-analyzer-ligneous");
        if (seed.Thorny)
            Line("vg-plant-analyzer-thorny");
        if (seed.Stinging)
            Line("vg-plant-analyzer-stinging");
        if (seed.Teleporting)
            Line("vg-plant-analyzer-teleporting");
        if (seed.Juicy == 1)
            Line("vg-plant-analyzer-juicy");
        else if (seed.Juicy == 2)
            Line("vg-plant-analyzer-very-juicy");
        if (seed.Biolum)
        {
            if (seed.BiolumColour is { } colour && colour != Color.White)
                d.Append(L("vg-plant-analyzer-biolum-colour", ("colour", colour.ToHex()))).Append("<br>");
            else
                Line(seed.BiolumColour == Color.White ? "vg-plant-analyzer-biolum-white" : "vg-plant-analyzer-biolum");
        }

        return d.ToString();
    }

    /// <summary>
    ///     The window: the plant and its genes (with how far they've drifted from the roundstart line), the scanned
    ///     tray's levels as bars, then vg13's report text (chemicals, needs and tolerances, traits).
    /// </summary>
    private void OnNanoData(Entity<VgPlantAnalyzerComponent> ent, ref VgNanoDataEvent args)
    {
        if (ent.Comp.LastScan is not { } scan)
        {
            args.Data = new { HasScan = false };
            return;
        }

        var seed = scan.Seed;
        string L(string key, params (string, object)[] a) => Loc.GetString(key, a);

        // A roundstart line compares with itself; a mutated or modified line with nothing, so no deltas.
        VgSeedData? original = _proto.TryIndex<VgSeedPrototype>(seed.Name, out var proto) ? proto.Seed : null;
        object Gene(string key, float value, float? baseValue, bool lowerIsBetter = false)
        {
            string? delta = null;
            var good = false;
            if (baseValue is { } b && MathF.Abs(value - b) > 0.005f)
            {
                var diff = value - b;
                delta = diff.ToString("+0.##;-0.##", CultureInfo.InvariantCulture);
                good = (diff > 0) != lowerIsBetter;
            }
            return new { Name = L(key), Value = Num(value), Delta = delta, Good = good };
        }

        object? tray = null;
        if (scan.Tray is { } t)
        {
            const float max = 100;
            object Metric(string label, float value, float cap, string text, string color) =>
                new { Label = label, Value = value, Max = cap, Text = text, Color = color };
            string Level(float v, bool lowIsBad) => (lowIsBad ? v < 25 : v > 75) ? "bad" : (lowIsBad ? v < 50 : v > 50) ? "average" : "good";

            var growth = t.Dead ? L("vg-plant-analyzer-ui-dead")
                : t.Harvest > 0 ? L("vg-plant-analyzer-ui-ready")
                : L("vg-plant-analyzer-ui-age", ("age", Num(t.Age)), ("maturation", Num(seed.Maturation)));
            var healthPct = seed.Endurance > 0 ? t.Health / seed.Endurance * 100 : 0;
            var warnings = new List<string>();
            if (t.ImproperLight)
                warnings.Add(L("vg-plant-analyzer-ui-warn-light"));
            if (t.ImproperHeat)
                warnings.Add(L("vg-plant-analyzer-ui-warn-heat"));
            if (t.ImproperKpa)
                warnings.Add(L("vg-plant-analyzer-ui-warn-pressure"));
            if (t.MissingGas > 0)
                warnings.Add(L("vg-plant-analyzer-ui-warn-gas"));

            tray = new
            {
                Status = t.Dead || t.Harvest > 0 ? growth : null,
                Dead = t.Dead,
                Warnings = warnings,
                Metrics = new[]
                {
                    Metric(L("vg-plant-analyzer-ui-health"), MathF.Max(0, t.Health), MathF.Max(1, seed.Endurance),
                        $"{Num(t.Health)} / {Num(seed.Endurance)}", Level(healthPct, true)),
                    Metric(L("vg-plant-analyzer-ui-growth"), t.Dead || t.Harvest > 0 || seed.Maturation <= 0 ? 1 : MathF.Min(t.Age, seed.Maturation),
                        t.Dead || t.Harvest > 0 || seed.Maturation <= 0 ? 1 : seed.Maturation, growth, t.Dead ? "bad" : "good"),
                    Metric(L(t.Hematophage ? "vg-plant-analyzer-ui-blood" : "vg-plant-analyzer-ui-water"), t.Water, max,
                        $"{Num(t.Water)} / {max}", Level(t.Water, true)),
                    Metric(L("vg-plant-analyzer-ui-nutrients"), t.Nutrient, max, $"{Num(t.Nutrient)} / {max}", Level(t.Nutrient, true)),
                    Metric(L("vg-plant-analyzer-ui-toxins"), t.Toxin, max, $"{Num(t.Toxin)} / {max}", Level(t.Toxin, false)),
                    Metric(L("vg-plant-analyzer-ui-pests"), t.Pest, max,
                        $"{Num(t.Pest)} / {max} ({L("vg-plant-analyzer-ui-tolerates", ("amount", Num(seed.PestTolerance)))})", Level(t.Pest, false)),
                    Metric(L("vg-plant-analyzer-ui-weeds"), t.Weed, max,
                        $"{Num(t.Weed)} / {max} ({L("vg-plant-analyzer-ui-tolerates", ("amount", Num(seed.WeedTolerance)))})", Level(t.Weed, false)),
                },
            };
        }

        var chems = new List<string>();
        if (scan.ShowProduces)
        {
            chems.Add(L("vg-plant-analyzer-will-produce"));
            foreach (var chem in seed.Chems)
                chems.Add($"- {ReagentName(chem.Reagent.Id)}");
        }
        if (scan.Contents is { Count: > 0 } contents)
        {
            chems.Add(L("vg-plant-analyzer-contains"));
            foreach (var r in contents)
                chems.Add($"- {ReagentName(r.Reagent.Prototype)}, {L("vg-plant-analyzer-units", ("units", r.Quantity))}");
        }

        args.Data = new
        {
            HasScan = true,
            Name = string.IsNullOrEmpty(seed.DisplayName) ? seed.SeedName : seed.DisplayName,
            Variety = L("vg-plant-analyzer-ui-variety", ("uid", seed.Uid)),
            Produce = seed.Products.Count > 0 ? seed.Products[0].ToString() : null,
            Genes = new[]
            {
                Gene("vg-plant-analyzer-endurance", seed.Endurance, original?.Endurance),
                Gene("vg-plant-analyzer-yield", seed.Yield, original?.Yield),
                Gene("vg-plant-analyzer-lifespan", seed.Lifespan, original?.Lifespan),
                Gene("vg-plant-analyzer-maturation", seed.Maturation, original?.Maturation, lowerIsBetter: true),
                Gene("vg-plant-analyzer-production", seed.Production, original?.Production, lowerIsBetter: true),
                Gene("vg-plant-analyzer-potency", seed.Potency, original?.Potency),
            },
            Tray = tray,
            Chemicals = chems,
            Needs = NeedLines(seed),
            Traits = TraitLines(seed),
        };
    }

    /// <summary>vg13's needs and tolerances, gases included, in its own sentences.</summary>
    private List<string> NeedLines(VgSeedData seed)
    {
        var lines = new List<string>();
        void Line(string key, params (string, object)[] args) => lines.Add(Loc.GetString(key, args));

        if (seed.NutrientConsumption == 0)
            Line("vg-plant-analyzer-no-nutrients");
        else
            Line("vg-plant-analyzer-nutrients", ("amount", Num(seed.NutrientConsumption)));

        if (seed.FluidConsumption == 0)
            Line("vg-plant-analyzer-no-fluids");
        else if (seed.ToxinAffinity < 5)
            Line("vg-plant-analyzer-water", ("amount", Num(seed.FluidConsumption)));
        else if (seed.ToxinAffinity > 7)
            Line("vg-plant-analyzer-toxins", ("amount", Num(seed.FluidConsumption)));
        else
            Line("vg-plant-analyzer-both", ("amount", Num(seed.FluidConsumption * 0.5f)));

        Line("vg-plant-analyzer-heat", ("ideal", Num(seed.IdealHeat)), ("tolerance", Num(seed.HeatTolerance)));
        Line("vg-plant-analyzer-pressure", ("low", Num(seed.LowKpaTolerance)), ("high", Num(seed.HighKpaTolerance)));
        Line("vg-plant-analyzer-light", ("ideal", Num(seed.IdealLight)), ("tolerance", Num(seed.LightTolerance)));

        var affinity = seed.ToxinAffinity < 5 ? "low" : seed.ToxinAffinity > 7 ? "high" : "mid";
        Line($"vg-plant-analyzer-affinity-{affinity}", ("affinity", Num(seed.ToxinAffinity)));
        Line($"vg-plant-analyzer-pests-{Sensitivity(seed.PestTolerance)}", ("tolerance", Num(seed.PestTolerance)));
        Line($"vg-plant-analyzer-weeds-{Sensitivity(seed.WeedTolerance)}", ("tolerance", Num(seed.WeedTolerance)));

        foreach (var (gas, moles) in seed.ConsumeGasses)
            Line("vg-plant-analyzer-consume-gas", ("moles", Num(moles)), ("gas", gas.ToString().ToLowerInvariant()));
        if (seed.GasAbsorb)
            Line("vg-plant-analyzer-gas-absorb");
        foreach (var (gas, moles) in seed.ExudeGasses)
        {
            var amount = MathF.Max(1, MathF.Round(moles * MathF.Round(seed.Potency) / seed.ExudeGasses.Count));
            Line("vg-plant-analyzer-exude-gas", ("moles", Num(amount)), ("gas", gas.ToString().ToLowerInvariant()));
        }
        return lines;
    }

    /// <summary>vg13's harvest, mutation and trait sentences.</summary>
    private List<string> TraitLines(VgSeedData seed)
    {
        var lines = new List<string>();
        void Line(string key, params (string, object)[] args) => lines.Add(Loc.GetString(key, args));

        if (seed.HarvestRepeat > 0)
            Line("vg-plant-analyzer-repeat");
        if (seed.HarvestRepeat > 1)
            Line("vg-plant-analyzer-auto-harvest");
        if (seed.Immutable == -1)
            Line("vg-plant-analyzer-mutable");
        else if (seed.Immutable > 0)
            Line("vg-plant-analyzer-immutable");
        if (seed.Mutants.Count > 0)
            Line("vg-plant-analyzer-mutants");
        if (seed.Products.Count > 0)
            Line("vg-plant-analyzer-products", ("count", seed.Products.Count));
        if (seed.Spread == 1)
            Line("vg-plant-analyzer-creep");
        else if (seed.Spread == 2)
            Line("vg-plant-analyzer-vine");
        if (seed.Hematophage)
            Line("vg-plant-analyzer-hematophage");
        if (seed.Voracious == 1)
            Line("vg-plant-analyzer-omnivorous");
        else if (seed.Voracious == 2)
            Line("vg-plant-analyzer-carnivorous");
        if (seed.AlterTemp != 0)
            Line("vg-plant-analyzer-alter-temp");
        if (seed.Ligneous)
            Line("vg-plant-analyzer-ligneous");
        if (seed.Thorny)
            Line("vg-plant-analyzer-thorny");
        if (seed.Stinging)
            Line("vg-plant-analyzer-stinging");
        if (seed.Teleporting)
            Line("vg-plant-analyzer-teleporting");
        if (seed.Juicy == 1)
            Line("vg-plant-analyzer-juicy");
        else if (seed.Juicy == 2)
            Line("vg-plant-analyzer-very-juicy");
        if (seed.Biolum)
        {
            if (seed.BiolumColour is { } colour && colour != Color.White)
                Line("vg-plant-analyzer-biolum-colour", ("colour", colour.ToHex()));
            else
                Line(seed.BiolumColour == Color.White ? "vg-plant-analyzer-biolum-white" : "vg-plant-analyzer-biolum");
        }
        return lines;
    }

    private static string Sensitivity(float tolerance) => tolerance < 30 ? "low" : tolerance > 70 ? "high" : "mid";
}
