using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.Chemistry.Machines;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Kitchen;
using Content.Shared.Atmos;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 microwave.dm and recipe.dm. Ingredients go in, reagents pour in through SS14's transfer; cooking picks the
///     recipe the contents make exactly (select_recipe()), or warms a lone item, or burns it all into a mess.
/// </summary>
public sealed class VgMicrowaveSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgChemTemperSystem _temper = default!;
    [Dependency] private VgMultispawnerSystem _multispawner = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string BadRecipe = "VgFoodBadrecipe";
    private const string Slag = "VgTrashSlag";
    private const string CarpSliders = "VgFoodMultispawnerSliderCarp";
    private const string ToxicCarpSliders = "VgFoodMultispawnerSliderToxiccarp";

    /// <summary>vg13 COOKTEMP_READY: food comes out at 100 C at least.</summary>
    public const float CookTempReady = Atmospherics.T0C + 100;

    /// <summary>vg13 COOKTEMP_HUMANSAFE: the cooking itself heats no further than this.</summary>
    public const float CookTempHumanSafe = 360.15f - 1;

    private List<VgRecipePrototype> _recipes = new();
    private readonly HashSet<string> _acceptableReagents = new();
    private readonly HashSet<EntProtoId> _acceptableItems = new();
    private readonly Dictionary<string, HashSet<string>> _ancestors = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMicrowaveComponent, ComponentInit>((uid, comp, _) => _container.EnsureContainer<Container>(uid, comp.Container));
        SubscribeLocalEvent<VgMicrowaveComponent, MapInitEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgMicrowaveComponent, PowerChangedEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgMicrowaveComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgMicrowaveComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgMicrowaveComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgMicrowaveComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<VgMicrowaveComponent, GetDumpableVerbEvent>((uid, _, args) => args.Verb = Loc.GetString("vg-microwave-dump-verb", ("machine", uid)));
        SubscribeLocalEvent<VgMicrowaveComponent, DumpEvent>(OnDump);
        SubscribeLocalEvent<VgMicrowaveComponent, VgMicrowaveRepairDoAfterEvent>(OnRepair);
        SubscribeLocalEvent<VgMicrowaveComponent, SolutionChangedEvent>((Entity<VgMicrowaveComponent> ent, ref SolutionChangedEvent _) => UpdateUi(ent));
        SubscribeLocalEvent<VgMicrowaveComponent, EntInsertedIntoContainerMessage>((uid, comp, _) => UpdateUi((uid, comp)));
        SubscribeLocalEvent<VgMicrowaveComponent, EntRemovedFromContainerMessage>((uid, comp, _) => UpdateUi((uid, comp)));
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        Subs.BuiEvents<VgMicrowaveComponent>(VgMicrowaveUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>((uid, comp, _) => UpdateUi((uid, comp)));
            subs.Event<VgMicrowaveActionMessage>(OnAction);
        });

        LoadRecipes();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<VgRecipePrototype>() || args.WasModified<EntityPrototype>())
            LoadRecipes();
    }

    /// <summary>vg13 New(): the recipes a microwave can make, highest priority first, and what it takes in.</summary>
    private void LoadRecipes()
    {
        _ancestors.Clear();
        _recipes = _proto.EnumeratePrototypes<VgRecipePrototype>()
            .Where(r => (r.CookableWith & (VgCookingMethod.Microwave | VgCookingMethod.Mixing)) != 0)
            .OrderByDescending(r => r.Priority)
            .ThenBy(r => r.ID)
            .ToList();
        _acceptableReagents.Clear();
        _acceptableItems.Clear();
        foreach (var recipe in _recipes)
        {
            _acceptableItems.UnionWith(recipe.Items);
            foreach (var r in recipe.Reagents)
                _acceptableReagents.UnionWith(r.Reagents.Select(x => x.Id));
        }
    }

    /// <summary>The entity's prototype and every parent: vg13 istype().</summary>
    private HashSet<string> Ancestors(EntityUid uid)
    {
        var id = MetaData(uid).EntityPrototype?.ID;
        if (id == null)
            return new HashSet<string>();
        if (_ancestors.TryGetValue(id, out var set))
            return set;

        set = new HashSet<string> { id };
        foreach (var parent in _proto.EnumerateAllParents<EntityPrototype>(id))
            set.Add(parent.id);
        _ancestors[id] = set;
        return set;
    }

    private bool IsA(EntityUid uid, EntProtoId type) => Ancestors(uid).Contains(type.Id);

    private Container Contents(EntityUid uid, VgMicrowaveComponent comp) => _container.EnsureContainer<Container>(uid, comp.Container);

    private Solution? Reagents(EntityUid uid, VgMicrowaveComponent comp) =>
        _solutions.TryGetSolution(uid, comp.Solution, out _, out var solution) ? solution : null;

    // ---------------------------------------------------------------- adding things (vg13 attackby())

    private void OnInteractUsing(Entity<VgMicrowaveComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var comp = ent.Comp;
        var used = args.Used;
        var user = args.User;

        if (comp.Broken > 0)
        {
            var quality = comp.Broken == 2 ? "Screwing" : "Prying";
            if (comp.Broken == 1)
                quality = "Anchoring";
            if (_tool.HasQuality(used, quality))
            {
                args.Handled = true;
                _vgPopup.Visible(ent, Loc.GetString("vg-microwave-fix-start-others", ("user", user)), Loc.GetString("vg-microwave-fix-start"), null, PopupType.Small);
                _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(2), new VgMicrowaveRepairDoAfterEvent(), ent, ent, used)
                {
                    BreakOnMove = true,
                    NeedHand = true,
                });
                return;
            }

            // Tools for taking it apart still work; anything else is refused.
            if (HasComp<Content.Shared.Tools.Components.ToolComponent>(used))
                return;
            args.Handled = true;
            _vgPopup.Self(user, Loc.GetString("vg-microwave-broken"), null);
            return;
        }

        if (comp.Dirty >= 100)
        {
            if (CanClean(used))
            {
                args.Handled = true;
                _vgPopup.Visible(ent, Loc.GetString("vg-microwave-clean-start-others", ("user", user)), Loc.GetString("vg-microwave-clean-start"), null, PopupType.Small);
                _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(2), new VgMicrowaveRepairDoAfterEvent(), ent, ent, used)
                {
                    BreakOnMove = true,
                    NeedHand = true,
                });
                return;
            }

            if (HasComp<Content.Shared.Tools.Components.ToolComponent>(used))
                return;
            args.Handled = true;
            _vgPopup.Self(user, Loc.GetString("vg-microwave-too-dirty"), null);
            return;
        }

        if (comp.Operating)
        {
            args.Handled = true;
            _vgPopup.Self(user, Loc.GetString("vg-microwave-busy"), null);
            return;
        }

        // Tools, and containers pouring in (SS14's solution transfer), are left to their own systems.
        if (HasComp<Content.Shared.Tools.Components.ToolComponent>(used) || HasComp<StorageComponent>(used))
            return;

        if (_solutions.TryGetDrainableSolution(used, out _, out var poured) && !HasComp<VgFoodComponent>(used) && !HasComp<VgGrownComponent>(used))
        {
            // vg13: every reagent in the container must be one some recipe uses.
            if (poured.Contents.Any(r => !_acceptableReagents.Contains(r.Reagent.Prototype)))
            {
                args.Handled = true;
                _vgPopup.Self(user, Loc.GetString("vg-microwave-unsuitable", ("item", used)), null);
            }
            return;
        }

        args.Handled = true;
        if (Contents(ent, comp).Count >= comp.Limit)
        {
            _vgPopup.Self(user, Loc.GetString("vg-microwave-full"), null);
            return;
        }

        // vg13: recipe ingredients, and any snack (to warm it up).
        if (!Acceptable(used))
        {
            _vgPopup.Self(user, Loc.GetString("vg-microwave-no-idea", ("item", used)), null);
            return;
        }

        if (!_hands.TryDrop(user, used) || !_container.Insert(used, Contents(ent, comp)))
            return;

        _vgPopup.Visible(ent, Loc.GetString("vg-microwave-add-others", ("user", user), ("item", used)),
            Loc.GetString("vg-microwave-add", ("item", used)), null, PopupType.Small);
        AutoCook(ent, user);
    }

    private bool Acceptable(EntityUid item)
    {
        if (HasComp<VgFoodComponent>(item) || HasComp<VgGrownComponent>(item) || HasComp<Content.Shared.Nutrition.Components.EdibleComponent>(item))
            return true;
        var ancestors = Ancestors(item);
        return _acceptableItems.Any(i => ancestors.Contains(i.Id));
    }

    /// <summary>vg13: soap, or a container of nothing but space cleaner, 5 units or more.</summary>
    private bool CanClean(EntityUid used)
    {
        if (HasComp<CleansForensicsComponent>(used))
            return true;
        return _solutions.TryGetDrainableSolution(used, out _, out var solution) && solution.Contents.Count == 1 &&
               solution.GetTotalPrototypeQuantity("SpaceCleaner") >= 5;
    }

    private void OnRepair(Entity<VgMicrowaveComponent> ent, ref VgMicrowaveRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;
        args.Handled = true;
        var user = args.User;
        var comp = ent.Comp;

        if (comp.Broken == 2 && _tool.HasQuality(used, "Screwing"))
        {
            comp.Broken = 1;
            _vgPopup.Visible(ent, Loc.GetString("vg-microwave-fix-part-others", ("user", user)), Loc.GetString("vg-microwave-fix-part"), null, PopupType.Small);
        }
        else if (comp.Broken == 1 && _tool.HasQuality(used, "Anchoring"))
        {
            comp.Broken = 0;
            comp.Dirty = 0;
            _vgPopup.Visible(ent, Loc.GetString("vg-microwave-fixed-others", ("user", user)), Loc.GetString("vg-microwave-fixed"), null, PopupType.Small);
        }
        else if (comp.Dirty >= 100 && CanClean(used))
        {
            if (_solutions.TryGetDrainableSolution(used, out var soln, out _) && !HasComp<CleansForensicsComponent>(used))
                _solutions.RemoveReagent(soln.Value, "SpaceCleaner", 5);
            comp.Dirty = 0;
            comp.Broken = 0;
            _vgPopup.Visible(ent, Loc.GetString("vg-microwave-cleaned-others", ("user", user)), Loc.GetString("vg-microwave-cleaned"), null, PopupType.Small);
        }

        UpdateIcon(ent);
        UpdateUi(ent);
    }

    // vg13: a plant bag gives up its snacks.
    private void OnDump(Entity<VgMicrowaveComponent> ent, ref DumpEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (ent.Comp.Broken > 0 || ent.Comp.Dirty >= 100 || ent.Comp.Operating)
            return;

        var contents = Contents(ent, ent.Comp);
        foreach (var item in args.DumpQueue)
        {
            if (!HasComp<VgFoodComponent>(item) && !HasComp<VgGrownComponent>(item))
                continue;
            if (contents.Count >= ent.Comp.Limit)
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-microwave-brim"), null);
                break;
            }
            _container.Insert(item, contents);
            args.PlaySound = true;
            AutoCook(ent, args.User);
        }
    }

    /// <summary>vg13 CAN_AUTOMAKE_SOMETHING.</summary>
    private void AutoCook(Entity<VgMicrowaveComponent> ent, EntityUid user)
    {
        if (ent.Comp.AutoMake && ent.Comp.ScanningPower >= 2 && SelectRecipe(ent) != null)
            Cook(ent, user);
    }

    // ---------------------------------------------------------------- recipes (recipe.dm)

    /// <summary>vg13 check_reagents(): 1 exactly, 0 not enough, -1 too much.</summary>
    private static int CheckReagents(VgRecipePrototype recipe, Solution? available)
    {
        var result = 1;
        foreach (var required in recipe.Reagents)
        {
            var found = false;
            foreach (var id in required.Reagents)
            {
                var amount = available?.GetTotalPrototypeQuantity(id).Float() ?? 0;
                if (MathF.Abs(amount - required.Amount) < 0.1f)
                {
                    found = true;
                    if (amount > required.Amount)
                        result = -1;
                    break;
                }
            }

            if (!found)
                return 0;
        }

        if (recipe.Reagents.Count < (available?.Contents.Count ?? 0))
            return -1;
        return result;
    }

    /// <summary>vg13 check_items(): every item ticks off one the recipe wants.</summary>
    private int CheckItems(VgRecipePrototype recipe, IReadOnlyList<EntityUid> contents)
    {
        if (recipe.Items.Count == 0)
            return contents.Count > 0 ? -1 : 1;

        var result = 1;
        var checklist = recipe.Items.ToList();
        foreach (var item in contents)
        {
            var index = checklist.FindIndex(type => IsA(item, type));
            if (index >= 0)
                checklist.RemoveAt(index);
            else
                result = -1;
        }

        return checklist.Count > 0 ? 0 : result;
    }

    /// <summary>vg13 select_recipe(): what the contents make exactly; with several, the one with most items, then reagents.</summary>
    public VgRecipePrototype? SelectRecipe(Entity<VgMicrowaveComponent> ent)
    {
        var reagents = Reagents(ent, ent.Comp);
        var contents = Contents(ent, ent.Comp).ContainedEntities;
        VgRecipePrototype? best = null;
        int items = 0, reagentCount = 0;
        foreach (var recipe in _recipes)
        {
            if (CheckReagents(recipe, reagents) != 1 || CheckItems(recipe, contents) != 1)
                continue;
            if (best == null || recipe.Items.Count > items || recipe.Items.Count == items && recipe.Reagents.Count > reagentCount)
            {
                best = recipe;
                items = recipe.Items.Count;
                reagentCount = recipe.Reagents.Count;
            }
        }

        return best;
    }

    // ---------------------------------------------------------------- cooking (vg13 cook())

    public void Cook(Entity<VgMicrowaveComponent> ent, EntityUid? user)
    {
        var comp = ent.Comp;
        if (comp.Operating || comp.Broken > 0 || comp.Dirty >= 100 || !_power.IsPowered(ent.Owner))
            return;

        var contents = Contents(ent, comp).ContainedEntities;
        var reagents = Reagents(ent, comp);
        var volume = reagents?.Volume ?? FixedPoint2.Zero;
        var seconds = 10f;
        comp.Recipe = null;

        if (volume == 0 && contents.Count == 0)
        {
            comp.Run = VgMicrowaveRun.DryRun;
        }
        else if (SelectRecipe(ent) is { } recipe)
        {
            comp.Run = VgMicrowaveRun.Recipe;
            comp.Recipe = recipe.ID;
            // vg13 running(halftime) twice, a second each.
            seconds = MathF.Round(recipe.Time / 2) * 2;
        }
        else if (contents.Any(e => HasComp<Content.Shared.PowerCell.Components.PowerCellComponent>(e)))
        {
            comp.Run = VgMicrowaveRun.Cell;
            seconds = 4;
        }
        else if (contents.Any(IsElectronic))
        {
            comp.Run = VgMicrowaveRun.Electronics;
            seconds = 4;
        }
        else if (contents.Count == 1 && volume == 0)
        {
            comp.Run = VgMicrowaveRun.WarmUp;
        }
        else
        {
            comp.Dirty++;
            if (_random.Prob(MathF.Max(10, comp.Dirty * 5) / 100f))
            {
                comp.Run = VgMicrowaveRun.Muck;
                seconds = 4;
            }
            else if (contents.Any(e => !HasComp<VgFoodComponent>(e) && !HasComp<VgGrownComponent>(e)))
            {
                comp.Run = VgMicrowaveRun.BreakFail;
                seconds = 4;
            }
            else
            {
                comp.Run = VgMicrowaveRun.Fail;
            }
        }

        seconds /= comp.SpeedMultiplier;
        comp.Operating = true;
        comp.Half = _timing.CurTime + TimeSpan.FromSeconds(seconds / 2);
        comp.End = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        _vgPopup.Visible(ent, Loc.GetString("vg-microwave-on"), null, null, PopupType.Small);
        UpdateIcon(ent);
        UpdateUi(ent);
    }

    /// <summary>vg13: PDAs, pAI and AI cards, circuit boards, cells and metal utensils spark.</summary>
    private bool IsElectronic(EntityUid uid)
    {
        return HasComp<Content.Shared.PDA.PdaComponent>(uid) || HasComp<Content.Shared.Construction.Components.MachineBoardComponent>(uid) ||
               HasComp<Content.Shared.Construction.Components.ComputerBoardComponent>(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgMicrowaveComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.IconReset != TimeSpan.Zero && now >= comp.IconReset)
            {
                comp.IconReset = TimeSpan.Zero;
                UpdateIcon((uid, comp));
            }

            if (!comp.Operating)
                continue;

            var ent = (uid, comp);
            // vg13 running(): no power or broken stops it; a recipe stopped in its second half burns.
            if (!_power.IsPowered(uid) || comp.Broken > 0)
            {
                var burn = comp.Run == VgMicrowaveRun.Recipe && now >= comp.Half;
                Abort(ent);
                if (burn)
                    Eject(uid, Fail(ent));
                continue;
            }

            if (now >= comp.End)
                Finish(ent);
        }
    }

    private void Abort(Entity<VgMicrowaveComponent> ent)
    {
        ent.Comp.Operating = false;
        ent.Comp.Run = VgMicrowaveRun.None;
        UpdateIcon(ent);
        UpdateUi(ent);
    }

    private void Finish(Entity<VgMicrowaveComponent> ent)
    {
        var comp = ent.Comp;
        var run = comp.Run;
        comp.Operating = false;
        comp.Run = VgMicrowaveRun.None;

        switch (run)
        {
            case VgMicrowaveRun.DryRun:
                Stop(ent, false);
                break;
            case VgMicrowaveRun.WarmUp:
            {
                Stop(ent, true);
                var inside = Contents(ent, comp).ContainedEntities;
                EntityUid? item = inside.Count > 0 ? inside[0] : null;
                if (item != null)
                {
                    WarmUp(item.Value, comp);
                    Eject(ent, item.Value);
                }
                break;
            }
            case VgMicrowaveRun.Recipe:
            {
                var recipe = comp.Recipe != null && _proto.TryIndex<VgRecipePrototype>(comp.Recipe, out var r) ? r : null;
                // Something changed while it cooked: vg13 picks the recipe when it starts, and its make_food() takes what's there.
                var cooked = recipe != null ? MakeFood(ent, recipe) : Fail(ent);
                Stop(ent, true);
                if (recipe != null && (recipe.CookableWith & ~VgCookingMethod.Mixing) != 0 || recipe == null)
                    HeatCooked(cooked, comp, recipe);
                Eject(ent, cooked);
                break;
            }
            case VgMicrowaveRun.Fail:
                Stop(ent, false);
                Eject(ent, Fail(ent));
                break;
            case VgMicrowaveRun.Muck:
                Muck(ent);
                Eject(ent, Fail(ent));
                break;
            case VgMicrowaveRun.BreakFail:
                Break(ent);
                Eject(ent, Fail(ent));
                break;
            case VgMicrowaveRun.Cell:
                _vgPopup.Visible(ent, Loc.GetString("vg-microwave-sparks-violently", ("item", Contents(ent, comp).ContainedEntities.First(e => HasComp<Content.Shared.PowerCell.Components.PowerCellComponent>(e)))), null, null);
                Break(ent);
                _audio.PlayPvs(comp.DingSound, ent);
                Empty(ent);
                // vg13 explosion(turf, -1, 0, 2): a light blast.
                _explosion.QueueExplosion(ent, "Default", 5, 5, 2, canCreateVacuum: false);
                break;
            case VgMicrowaveRun.Electronics:
                _vgPopup.Visible(ent, Loc.GetString("vg-microwave-sparks", ("item", Contents(ent, comp).ContainedEntities.First(IsElectronic))), null, null);
                Break(ent);
                _audio.PlayPvs(comp.DingSound, ent);
                Empty(ent);
                if (_proto.HasIndex<EntityPrototype>(Slag))
                    Spawn(Slag, Transform(ent).Coordinates);
                break;
        }

        UpdateIcon(ent);
        UpdateUi(ent);
    }

    /// <summary>vg13 stop(): ding, and the door flicks open after cooking something.</summary>
    private void Stop(Entity<VgMicrowaveComponent> ent, bool flickDoor)
    {
        _audio.PlayPvs(ent.Comp.DingSound, ent);
        if (flickDoor)
        {
            ent.Comp.IconState = "mwo";
            Dirty(ent);
            ent.Comp.IconReset = _timing.CurTime + TimeSpan.FromSeconds(1.5);
        }
    }

    /// <summary>vg13 muck(): covered in muck until cleaned.</summary>
    private void Muck(Entity<VgMicrowaveComponent> ent)
    {
        _audio.PlayPvs(ent.Comp.SplatSound, ent);
        _vgPopup.Visible(ent, Loc.GetString("vg-microwave-muck"), null, null);
        ent.Comp.Dirty = 100;
        ent.Comp.IconState = "mwbloody-flick";
        Dirty(ent);
        ent.Comp.IconReset = _timing.CurTime + TimeSpan.FromSeconds(2);
        _audio.PlayPvs(ent.Comp.DingSound, ent);
    }

    /// <summary>vg13 broke().</summary>
    private void Break(Entity<VgMicrowaveComponent> ent)
    {
        _vgPopup.Visible(ent, Loc.GetString("vg-microwave-breaks"), null, null);
        ent.Comp.Broken = 2;
    }

    /// <summary>vg13 empty(): everything inside is destroyed.</summary>
    private void Empty(Entity<VgMicrowaveComponent> ent)
    {
        foreach (var item in Contents(ent, ent.Comp).ContainedEntities.ToList())
            QueueDel(item);
        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _))
            _solutions.RemoveAllSolution(soln.Value);
    }

    /// <summary>vg13 fail(): a burned mess of carbon, as much as there was stuff, and a tenth of that in toxin.</summary>
    private EntityUid Fail(Entity<VgMicrowaveComponent> ent)
    {
        var amount = 0f;
        foreach (var item in Contents(ent, ent.Comp).ContainedEntities.ToList())
        {
            amount++;
            if (_solutions.TryGetSolution(item, VgGrownSystem.Solution, out _, out var solution) && solution.Contents.Count > 0)
            {
                var master = solution.GetPrimaryReagentId();
                if (master != null)
                    amount += solution.GetReagentQuantity(master.Value).Float();
            }
            QueueDel(item);
        }

        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var own, out _))
            _solutions.RemoveAllSolution(own.Value);

        var mess = Spawn(BadRecipe, Transform(ent).Coordinates);
        _container.Insert(mess, Contents(ent, ent.Comp));
        if (_solutions.TryGetSolution(mess, VgGrownSystem.Solution, out var messSoln, out var messSolution))
        {
            _solutions.RemoveAllSolution(messSoln.Value);
            messSolution.MaxVolume = FixedPoint2.Max(messSolution.MaxVolume, FixedPoint2.New(amount * 1.1f));
            _solutions.TryAddReagent(messSoln.Value, "Carbon", FixedPoint2.New(amount), out _);
            _solutions.TryAddReagent(messSoln.Value, "Toxin", FixedPoint2.New(amount / 10), out _);
            if (messSolution.Temperature < CookTempReady)
                _solutions.SetTemperature(messSoln.Value, CookTempReady);
        }

        return mess;
    }

    /// <summary>vg13 make_food(): the result, with every ingredient's reagents (minus the forbidden ones).</summary>
    private EntityUid MakeFood(Entity<VgMicrowaveComponent> ent, VgRecipePrototype recipe)
    {
        var contents = Contents(ent, ent.Comp);
        var ingredients = contents.ContainedEntities.ToList();
        var resultId = recipe.Result;
        // vg13 /datum/recipe/sliders/carp/make_food(): carp that still has its poison sacs makes toxic sliders.
        if (resultId == CarpSliders && ingredients.Any(HasComp<VgPoisonSacsComponent>))
            resultId = ToxicCarpSliders;
        var result = Spawn(resultId, Transform(ent).Coordinates);
        _container.Insert(result, contents);

        _solutions.TryGetSolution(result, VgGrownSystem.Solution, out var resultSoln, out var resultSolution);
        foreach (var item in ingredients)
        {
            if (resultSoln != null && _solutions.TryGetSolution(item, VgGrownSystem.Solution, out var soln, out var solution))
            {
                foreach (var forbidden in recipe.ReagentsForbidden)
                    _solutions.RemoveReagent(soln.Value, forbidden, solution.GetTotalPrototypeQuantity(forbidden));
                var split = _solutions.SplitSolution(soln.Value, solution.Volume);
                resultSolution!.MaxVolume = FixedPoint2.Max(resultSolution.MaxVolume, resultSolution.Volume + split.Volume);
                _solutions.TryAddSolution(resultSoln.Value, split);
            }
            QueueDel(item);
        }

        // vg13 clear_reagents(): what the recipe needed in the microwave is used up.
        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var own, out _))
            _solutions.RemoveAllSolution(own.Value);
        return result;
    }

    /// <summary>
    ///     vg13 adjust_cooked_food_reagents_temperature(): the cooking's energy (time x 500 W x 90%) heats the food up to
    ///     a human-safe temperature, and it comes out at 100 C at least.
    /// </summary>
    private void HeatCooked(EntityUid cooked, VgMicrowaveComponent comp, VgRecipePrototype? recipe)
    {
        var seconds = recipe?.Time ?? 10;
        _temper.Heat(cooked, seconds * 500 * 0.9f, comp.Emagged ? null : CookTempHumanSafe);
        WarmUp(cooked, comp);
    }

    private void WarmUp(EntityUid item, VgMicrowaveComponent comp)
    {
        if (_solutions.TryGetSolution(item, VgGrownSystem.Solution, out var soln, out var solution) && solution.Temperature < CookTempReady)
            _solutions.SetTemperature(soln.Value, CookTempReady);
    }

    private void Eject(EntityUid microwave, EntityUid item)
    {
        if (TerminatingOrDeleted(item))
            return;
        _container.TryRemoveFromContainer(item, true);
        _multispawner.TrySpawn(item);
    }

    /// <summary>vg13 dispose(): everything comes out; the reagents are lost, into a held beaker if there's one.</summary>
    public void Dispose(Entity<VgMicrowaveComponent> ent, EntityUid? user)
    {
        var comp = ent.Comp;
        if (comp.Operating)
            return;

        foreach (var item in Contents(ent, comp).ContainedEntities.ToList())
            Eject(ent, item);

        if (_solutions.TryGetSolution(ent.Owner, comp.Solution, out var soln, out var solution) && solution.Volume > 0)
        {
            comp.Dirty++;
            if (comp.ReagentDisposal)
            {
                var recovered = false;
                if (user != null)
                {
                    foreach (var held in _hands.EnumerateHeld(user.Value))
                    {
                        if (!_solutions.TryGetRefillableSolution(held, out var target, out var targetSolution))
                            continue;
                        var moved = _solutions.SplitSolution(soln.Value, FixedPoint2.Min(solution.Volume, targetSolution.AvailableVolume));
                        _solutions.TryAddSolution(target.Value, moved);
                        _vgPopup.Self(user.Value, Loc.GetString("vg-microwave-recover", ("item", held)), null, PopupType.Small);
                        recovered = true;
                        break;
                    }
                }

                _ = recovered;
                _solutions.RemoveAllSolution(soln.Value);
            }
        }

        if (user != null)
            _vgPopup.Self(user.Value, Loc.GetString("vg-microwave-disposed"), null, PopupType.Small);
        UpdateUi(ent);
    }

    // ---------------------------------------------------------------- UI, verbs, examine, icon

    private void OnAction(Entity<VgMicrowaveComponent> ent, ref VgMicrowaveActionMessage args)
    {
        if (ent.Comp.Operating)
        {
            UpdateUi(ent);
            return;
        }

        switch (args.Action)
        {
            case VgMicrowaveAction.Cook:
                Cook(ent, args.Actor);
                break;
            case VgMicrowaveAction.Dispose:
                Dispose(ent, args.Actor);
                break;
            case VgMicrowaveAction.ToggleReagentDisposal:
                ent.Comp.ReagentDisposal = !ent.Comp.ReagentDisposal;
                break;
            case VgMicrowaveAction.ToggleAuto:
                ent.Comp.AutoMake = !ent.Comp.AutoMake;
                break;
        }

        UpdateUi(ent);
    }

    private void OnAltVerbs(Entity<VgMicrowaveComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_power.IsPowered(ent.Owner))
            return;
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-microwave-verb-cook"),
            Act = () => Cook(ent, user),
        });
    }

    private void OnVerbs(Entity<VgMicrowaveComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;
        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-microwave-verb-eject"),
            Act = () => Dispose(ent, user),
        });
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-microwave-verb-reagent-disposal"),
            Act = () =>
            {
                ent.Comp.ReagentDisposal = !ent.Comp.ReagentDisposal;
                UpdateUi(ent);
            },
        });
    }

    private void OnExamined(Entity<VgMicrowaveComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
        {
            args.PushMarkup(Loc.GetString("vg-microwave-examine-far"));
            return;
        }

        var lines = ContentsList(ent);
        if (lines.Count == 0)
        {
            args.PushMarkup(Loc.GetString("vg-microwave-examine-empty"));
            return;
        }

        args.PushMarkup(Loc.GetString("vg-microwave-examine-contains"));
        foreach (var line in lines)
            args.PushMarkup(line);
    }

    /// <summary>vg13 build_list_of_contents(): "Name: N things" a kind, then "Reagent: N units".</summary>
    private List<string> ContentsList(Entity<VgMicrowaveComponent> ent)
    {
        var counts = new Dictionary<string, (int Count, string? One, string? Many)>();
        var order = new List<string>();
        foreach (var item in Contents(ent, ent.Comp).ContainedEntities)
        {
            var name = Name(item);
            string? one = null, many = null;
            foreach (var (type, key) in Measures)
            {
                if (IsA(item, type))
                {
                    one = Loc.GetString($"vg-microwave-measure-{key}");
                    many = Loc.GetString($"vg-microwave-measure-{key}-plural");
                }
            }

            if (!counts.TryGetValue(name, out var entry))
                order.Add(name);
            counts[name] = (entry.Count + 1, one ?? entry.One, many ?? entry.Many);
        }

        var lines = new List<string>();
        foreach (var name in order)
        {
            var (n, one, many) = counts[name];
            var what = one == null ? (n == 1 ? name.ToLowerInvariant() : name.ToLowerInvariant() + "s") : n == 1 ? one : many!;
            lines.Add($"[bold]{FormattedEscape(char.ToUpperInvariant(name[0]) + name[1..])}:[/bold] {n} {FormattedEscape(what)}");
        }

        if (Reagents(ent, ent.Comp) is { } solution)
        {
            foreach (var reagent in solution.Contents)
            {
                var id = reagent.Reagent.Prototype;
                var display = id == "CapsaicinOil" ? Loc.GetString("vg-microwave-hotsauce")
                    : id == "FrostOil" ? Loc.GetString("vg-microwave-coldsauce")
                    : _proto.TryIndex<Content.Shared.Chemistry.Reagent.ReagentPrototype>(id, out var proto) ? proto.LocalizedName : id;
                lines.Add($"[bold]{FormattedEscape(display)}:[/bold] {Loc.GetString("vg-microwave-units", ("units", reagent.Quantity))}");
            }
        }

        return lines;
    }

    private static string FormattedEscape(string s) => Robust.Shared.Utility.FormattedMessage.EscapeText(s);

    private static readonly (EntProtoId Type, string Key)[] Measures =
    {
        ("VgFoodMeat", "meat"),
        ("VgFoodMeatCarpmeat", "fish"),
        ("VgFoodEgg", "egg"),
        ("VgFoodTofu", "tofu"),
        ("VgFoodDonkpocket", "turnover"),
        ("VgProduceSoybeans", "soybean"),
        ("VgProduceGrapes", "grapes"),
        ("VgProduceGreengrapes", "greengrapes"),
    };

    private void UpdateUi(Entity<VgMicrowaveComponent> ent)
    {
        if (!_ui.IsUiOpen(ent.Owner, VgMicrowaveUiKey.Key))
            return;

        var comp = ent.Comp;
        var status = comp.Broken > 0 ? VgMicrowaveStatus.Broken
            : comp.Operating ? VgMicrowaveStatus.Operating
            : comp.Dirty >= 100 ? VgMicrowaveStatus.Dirty
            : VgMicrowaveStatus.Ready;

        string? expected = null;
        var hazard = false;
        if (comp.ScanningPower >= 2 && status == VgMicrowaveStatus.Ready)
        {
            if (SelectRecipe(ent) is { } recipe)
                expected = _proto.Index(recipe.Result).Name;
            else
                hazard = Contents(ent, comp).ContainedEntities.Any(e => IsElectronic(e) || HasComp<Content.Shared.PowerCell.Components.PowerCellComponent>(e));
        }

        _ui.SetUiState(ent.Owner, VgMicrowaveUiKey.Key,
            new VgMicrowaveState(status, ContentsList(ent), expected, hazard, comp.ScanningPower, comp.AutoMake, comp.ReagentDisposal));
    }

    /// <summary>vg13 update_icon().</summary>
    private void UpdateIcon(Entity<VgMicrowaveComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.IconReset != TimeSpan.Zero)
            return;
        var powered = _power.IsPowered(ent.Owner);
        var state = comp.Broken > 0 ? "mwb"
            : comp.Operating ? "mw1"
            : !powered ? (comp.Dirty >= 100 ? "mwbloody0" : "mw0")
            : comp.Dirty >= 100 ? "mwbloody" : "mw";
        if (comp.IconState == state)
            return;
        comp.IconState = state;
        Dirty(ent);
    }
}
