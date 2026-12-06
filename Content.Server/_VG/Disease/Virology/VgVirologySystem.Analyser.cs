using System.Globalization;
using System.Linq;
using Content.Shared._VG.Disease;
using Content.Server._VG.Machines;
using Content.Shared._VG.Machines;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._VG.Disease.Virology;

/// <summary>
///     vg13 analyser.dm and the immunity scanner (items_devices.dm).
/// </summary>
public sealed partial class VgVirologySystem
{
    public const string AnalyserContainer = "vg_analyser_dish";

    /// <summary>
    ///     vg13 immunity scanner colours per antigen family.
    /// </summary>
    private static readonly Dictionary<string, string> AntigenColors = new()
    {
        ["O"] = "#80DEFF", ["A"] = "#80DEFF", ["B"] = "#80DEFF", ["Rh"] = "#80DEFF",
        ["Q"] = "#81FF9F", ["U"] = "#81FF9F", ["V"] = "#81FF9F",
        ["M"] = "#E6FF81", ["N"] = "#E6FF81", ["P"] = "#E6FF81",
        ["X"] = "#FF9681", ["Y"] = "#FF9681", ["Z"] = "#FF9681",
        ["C"] = "#F54B4B",
    };

    private void InitializeAnalyser()
    {
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, ComponentInit>(OnAnalyserInit);
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, InteractUsingEvent>(OnAnalyserInteractUsing);
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, InteractHandEvent>(OnAnalyserInteractHand);
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, VgAnalyseDishDoAfterEvent>(OnAnalysed);
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, GetVerbsEvent<AlternativeVerb>>(OnAnalyserAltVerbs);
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, GetVerbsEvent<Verb>>(OnAnalyserVerbs);
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, EntRemovedFromContainerMessage>(OnAnalyserRemoved);
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, PowerChangedEvent>((uid, comp, _) => UpdateAnalyser((uid, comp)));
        SubscribeLocalEvent<VgDiseaseAnalyserComponent, VgRefreshPartsEvent>(OnAnalyserParts);

        SubscribeLocalEvent<VgImmunityScannerComponent, AfterInteractEvent>(OnScannerAfterInteract);
    }

    #region Analyser

    private void OnAnalyserInit(Entity<VgDiseaseAnalyserComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, AnalyserContainer);
    }

    /// <summary>
    ///     vg13 analyser RefreshParts(): minimum_growth = 100 - 6 per scanning module tier above basic.
    /// </summary>
    private void OnAnalyserParts(Entity<VgDiseaseAnalyserComponent> ent, ref VgRefreshPartsEvent args)
    {
        var parts = EntityManager.System<VgMachinePartsSystem>();
        ent.Comp.MinimumGrowth = 100 - parts.SumAboveBasic(ent, VgPartKind.ScanningModule) * 6;
    }

    private void OnAnalyserInteractUsing(Entity<VgDiseaseAnalyserComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<VgVirusDishComponent>(args.Used))
            return;

        args.Handled = true;
        if (ent.Comp.Scanner is { } scanner)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-virology-analyser-busy", ("user", scanner), ("machine", ent)), null);
            return;
        }

        if (ent.Comp.Dish != null)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-virology-analyser-has-dish"), null);
            return;
        }

        if (!IsOpen(args.Used))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-virology-analyser-lid"), null);
            return;
        }

        if (!_container.Insert(args.Used, _container.GetContainer(ent, AnalyserContainer)))
            return;

        ent.Comp.Dish = args.Used;
        _vgPopup.Visible(args.User, Loc.GetString("vg-virology-insert-others", ("user", args.User), ("item", args.Used), ("machine", ent)),
            Loc.GetString("vg-virology-insert-self", ("item", args.Used), ("machine", ent)), null);
        _audio.PlayPvs(Click, ent);
        UpdateAnalyser(ent);
    }

    private void OnAnalyserRemoved(Entity<VgDiseaseAnalyserComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (ent.Comp.Dish == args.Entity)
            ent.Comp.Dish = null;
        UpdateAnalyser(ent);
    }

    private void EjectAnalyserDish(Entity<VgDiseaseAnalyserComponent> ent)
    {
        if (ent.Comp.Dish is not { } dish)
            return;
        _container.Remove(dish, _container.GetContainer(ent, AnalyserContainer));
        ent.Comp.Dish = null;
    }

    /// <summary>
    ///     vg13 analyser attack_hand(): an open dish grown enough is analysed over 5 seconds.
    /// </summary>
    private void OnAnalyserInteractHand(Entity<VgDiseaseAnalyserComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var user = args.User;

        if (!_power.IsPowered(ent.Owner))
        {
            _vgPopup.Self(user, Loc.GetString("vg-virology-unpowered", ("machine", ent)), null);
            if (ent.Comp.Dish != null)
            {
                _audio.PlayPvs(Click, ent);
                EjectAnalyserDish(ent);
            }

            return;
        }

        if (ent.Comp.Scanner is { } scanner)
        {
            _vgPopup.Self(user, Loc.GetString("vg-virology-analyser-busy", ("user", scanner), ("machine", ent)), null);
            return;
        }

        if (ent.Comp.Dish is not { } dishUid || !TryComp<VgVirusDishComponent>(dishUid, out var dish))
        {
            _vgPopup.Self(user, Loc.GetString("vg-virology-analyser-empty"), null);
            return;
        }

        if (dish.Growth < ent.Comp.MinimumGrowth)
        {
            AlertNoise(ent, "buzz");
            _disease.Say(ent, Loc.GetString("vg-virology-analyser-insufficient",
                ("growth", ent.Comp.MinimumGrowth.ToString(CultureInfo.InvariantCulture))));
            _vgPopup.Self(user, Loc.GetString("vg-virology-analyser-hint-food"), null);
            if (ent.Comp.MinimumGrowth >= 100)
                _vgPopup.Self(user, Loc.GetString("vg-virology-analyser-hint-parts"), null);
            EjectAnalyserDish(ent);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(5), new VgAnalyseDishDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        };
        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        ent.Comp.Scanner = user;
        _audio.PlayPvs(Heps, ent);
        _appearance.SetData(ent, VgVirologyVisuals.State, "analyser_processing");
        _appearance.SetData(ent, VgVirologyVisuals.Special, 1);
    }

    private void OnAnalysed(Entity<VgDiseaseAnalyserComponent> ent, ref VgAnalyseDishDoAfterEvent args)
    {
        ent.Comp.Scanner = null;
        if (args.Cancelled || args.Handled || !_power.IsPowered(ent.Owner) ||
            ent.Comp.Dish is not { } dishUid || !TryComp<VgVirusDishComponent>(dishUid, out var dish))
        {
            if (args.Cancelled)
                AlertNoise(ent, "buzz");
            UpdateAnalyser(ent);
            return;
        }

        args.Handled = true;
        AlertNoise(ent);
        if (dish.Disease is { } d)
        {
            if (_disease.AddToDb(d))
                _disease.Say(ent, Loc.GetString("vg-virology-analyser-added"));

            dish.Info = _disease.Info(d);
            ent.Comp.LastScanName = _disease.DbName(d, false);
            ent.Comp.LastScanInfo = dish.Info;
            dish.Analysed = true;
            RenameDish((dishUid, dish));
            UpdateDish((dishUid, dish));

            if (TryComp<ActorComponent>(args.User, out var actor))
                ShowPage(actor.PlayerSession, Name(dishUid), dish.Info, 600, 500);
        }

        EjectAnalyserDish(ent);
        UpdateAnalyser(ent);
    }

    private void OnAnalyserAltVerbs(Entity<VgDiseaseAnalyserComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Dish == null || ent.Comp.Scanner != null)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-virology-analyser-eject"),
            Act = () =>
            {
                _audio.PlayPvs(Click, ent);
                EjectAnalyserDish(ent);
            },
        });
    }

    /// <summary>
    ///     vg13 PrintPaper(): "Print last analysis".
    /// </summary>
    private void OnAnalyserVerbs(Entity<VgDiseaseAnalyserComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-virology-analyser-print"),
            Act = () => PrintAnalysis(ent, user),
        });
    }

    private void PrintAnalysis(Entity<VgDiseaseAnalyserComponent> ent, EntityUid user)
    {
        if (!_power.IsPowered(ent.Owner))
        {
            _vgPopup.Self(user, Loc.GetString("vg-virology-unpowered", ("machine", ent)), null);
            return;
        }

        var coords = Transform(ent).Coordinates;
        _audio.PlayPvs(Fax, coords);
        _vgPopup.Visible(ent, Loc.GetString("vg-virology-analyser-prints", ("machine", ent)), null, null);
        var paper = Spawn("Paper", coords);
        if (ent.Comp.LastScanName != string.Empty)
            _meta.SetEntityName(paper, ent.Comp.LastScanName);
        _paper.SetContent(paper, Content.Shared._VG.Chat.VgHtml.ToMarkup(ent.Comp.LastScanInfo));
    }

    /// <summary>
    ///     vg13 analyser update_icon().
    /// </summary>
    private void UpdateAnalyser(Entity<VgDiseaseAnalyserComponent> ent)
    {
        var powered = _power.IsPowered(ent.Owner);
        if (ent.Comp.Scanner == null)
        {
            _appearance.SetData(ent, VgVirologyVisuals.State, powered ? "analyser" : "analyser0");
            _appearance.SetData(ent, VgVirologyVisuals.Special, 0);
        }

        VgSlotVisual? slot = null;
        if (ent.Comp.Dish is { } dishUid && TryComp<VgVirusDishComponent>(dishUid, out var dish))
            slot = new VgSlotVisual(dish.Disease != null, dish.Disease?.Color ?? Color.White, 0, false, false, false, false, false, 0);
        _appearance.SetData(ent, VgVirologyVisuals.Slots, new VgSlotVisuals(new List<VgSlotVisual?> { slot }));
    }

    #endregion

    #region Immunity scanner

    /// <summary>
    ///     vg13 antibody_scanner attack() on a mob: its immune strength, antibodies and pathogens. preattack() on an
    ///     item: its sterility.
    /// </summary>
    private void OnScannerAfterInteract(Entity<VgImmunityScannerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (TryComp<VgDiseaseCarrierComponent>(target, out var carrier))
        {
            args.Handled = true;
            _audio.PlayPvs(Scan, args.User);
            if (TryComp<ActorComponent>(args.User, out var actor))
                ShowPage(actor.PlayerSession, Name(ent), ScannerReadout((target, carrier)), 600, 600);
            return;
        }

        if (!HasComp<Content.Shared.Item.ItemComponent>(target))
            return;

        args.Handled = true;
        _audio.PlayPvs(Scan, args.User);
        var sterility = _sterility.Get(target);
        var cls = sterility <= 0 ? "danger" : sterility >= 100 ? "notice" : "warning";
        _vgPopup.Self(args.User, Loc.GetString("vg-virology-scanner-sterility", ("class", cls), ("item", target),
            ("sterility", MathF.Round(sterility))), null);
        if (TryComp<VgVirusDishComponent>(target, out var dish) && IsOpen(target) && dish.Disease != null)
            _vgPopup.Self(args.User, Loc.GetString("vg-virology-scanner-dish-open"), null);
    }

    private string ScannerReadout(Entity<VgDiseaseCarrierComponent> ent)
    {
        var strength = _disease.EffectiveImmuneStrength(ent);
        var diseases = ent.Comp.Diseases;

        // vg13: the antigens with antibodies, and those of analysed pathogens it carries.
        var antigens = VgAntigens.All.Where(a => _disease.Antibody(ent, a) > 0 ||
            diseases.Any(kv => _disease.VirusDb.ContainsKey(kv.Key) && kv.Value.Antigens.Contains(a))).ToList();

        var info = $"Immune System Status: <b>{MathF.Round(strength * 100)}%</b>";
        info += "<br>Antibody Concentrations:<br>";
        info += string.Join("  ", antigens.Select(a =>
            $"<font color='{AntigenColors.GetValueOrDefault(a, "#FFFFFF")}'><b>{a}</b></font>: {MathF.Round(_disease.Antibody(ent, a) * strength)}%"));

        foreach (var (key, d) in diseases)
        {
            info += _disease.VirusDb.ContainsKey(key)
                ? $"<br><i>{_disease.DbName(d)} detected. Strength: {d.Strength}. Robustness: {d.Robustness}. Antigen: {d.AntigenString()}</i>"
                : $"<br><i>Unknown {VgDisease.FormName(d.Form)} detected. Strength: {d.Strength}</i>";
        }

        return info;
    }

    #endregion
}
