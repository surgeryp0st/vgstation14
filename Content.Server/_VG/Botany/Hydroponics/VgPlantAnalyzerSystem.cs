using System.Globalization;
using System.Linq;
using System.Text;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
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
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPlantAnalyzerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgPlantAnalyzerComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgPlantAnalyzerComponent, GetVerbsEvent<Verb>>(OnVerbs);
        Subs.BuiEvents<VgPlantAnalyzerComponent>(VgPlantAnalyzerUiKey.Key, subs =>
        {
            subs.Event<VgPlantAnalyzerPrintMessage>((uid, comp, args) => Print((uid, comp), args.Actor));
            subs.Event<VgPlantAnalyzerClearMessage>((uid, comp, args) =>
            {
                comp.LastData = null;
                comp.LastScan = null;
                _ui.CloseUi(uid, VgPlantAnalyzerUiKey.Key);
            });
        });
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
        _ui.OpenUi(ent.Owner, VgPlantAnalyzerUiKey.Key, user);
        _ui.SetUiState(ent.Owner, VgPlantAnalyzerUiKey.Key, new VgPlantAnalyzerState(ent.Comp.LastScan));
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

    private static string Sensitivity(float tolerance) => tolerance < 30 ? "low" : tolerance > 70 ? "high" : "mid";
}
