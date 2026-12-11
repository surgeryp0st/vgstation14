using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.Chemistry.Machines;
using Content.Server._VG.VGUI;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.VGUI;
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
    [Dependency] private Content.Server.Stack.StackSystem _stack = default!;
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
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgChemTemperSystem _temper = default!;
    [Dependency] private VgMultispawnerSystem _multispawner = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgRecipeSystem _recipe = default!;

    private const VgCookingMethod Methods = VgCookingMethod.Microwave | VgCookingMethod.Mixing;

    private const string Slag = "VgTrashSlag";

    /// <summary>vg13 COOKTEMP_READY: food comes out at 100 C at least.</summary>
    public const float CookTempReady = Atmospherics.T0C + 100;

    /// <summary>vg13 COOKTEMP_HUMANSAFE: the cooking itself heats no further than this.</summary>
    public const float CookTempHumanSafe = 360.15f - 1;


    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMicrowaveComponent, ComponentInit>((uid, comp, _) => _container.EnsureContainer<Container>(uid, comp.Container));
        SubscribeLocalEvent<VgMicrowaveComponent, MapInitEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgMicrowaveComponent, PowerChangedEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgMicrowaveComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgMicrowaveComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnConveyorAct);
        SubscribeLocalEvent<VgMicrowaveComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgMicrowaveComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgMicrowaveComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<VgMicrowaveComponent, GetDumpableVerbEvent>((uid, _, args) => args.Verb = Loc.GetString("vg-microwave-dump-verb", ("machine", uid)));
        SubscribeLocalEvent<VgMicrowaveComponent, DumpEvent>(OnDump);
        SubscribeLocalEvent<VgMicrowaveComponent, VgMicrowaveRepairDoAfterEvent>(OnRepair);
        SubscribeLocalEvent<VgMicrowaveComponent, SolutionChangedEvent>((Entity<VgMicrowaveComponent> ent, ref SolutionChangedEvent _) => UpdateUi(ent));
        SubscribeLocalEvent<VgMicrowaveComponent, EntInsertedIntoContainerMessage>((uid, comp, _) => UpdateUi((uid, comp)));
        SubscribeLocalEvent<VgMicrowaveComponent, EntRemovedFromContainerMessage>((uid, comp, _) => UpdateUi((uid, comp)));

        SubscribeLocalEvent<VgMicrowaveComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgMicrowaveComponent, VgUiActionEvent>(OnVgUiAction);
    }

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
            if (poured.Contents.Any(r => !_recipe.AcceptableReagent(Methods, r.Reagent.Prototype)))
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

    /// <summary>
    ///     vg13 conveyor_act(): a plant bag on the belt is emptied in (food only), anything it accepts goes in (one of a
    ///     stack), auto-cooking as it fills.
    /// </summary>
    private void OnConveyorAct(Entity<VgMicrowaveComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        var comp = ent.Comp;
        var contents = Contents(ent, comp);
        if (comp.Broken > 0 || comp.Dirty >= 100 || comp.Operating || contents.Count >= comp.Limit)
            return;

        if (TryComp<StorageComponent>(args.Item, out var bag))
        {
            foreach (var food in bag.Container.ContainedEntities.ToList())
            {
                if (!HasComp<VgFoodComponent>(food) && !HasComp<VgGrownComponent>(food))
                    continue;
                _container.Insert(food, contents);
                if (comp.AutoMake && comp.ScanningPower >= 2 && SelectRecipe(ent) != null)
                {
                    Cook(ent, null);
                    break;
                }
                if (contents.Count >= comp.Limit)
                    break;
            }
            return;
        }

        if (!Acceptable(args.Item))
            return;
        var item = args.Item;
        if (TryComp<Content.Shared.Stacks.StackComponent>(item, out var stack) && stack.Count > 1)
        {
            if (_stack.Split((item, stack), 1, Transform(ent).Coordinates) is not { } one)
                return;
            _container.Insert(one, contents);
            AutoCook(ent, null);
            return;
        }

        if (!_container.Insert(item, contents))
            return;
        args.Handled = true;
        AutoCook(ent, null);
    }

    private bool Acceptable(EntityUid item)
    {
        if (HasComp<VgFoodComponent>(item) || HasComp<VgGrownComponent>(item) || HasComp<Content.Shared.Nutrition.Components.EdibleComponent>(item))
            return true;
        return _recipe.AcceptableItem(Methods, item);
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
    private void AutoCook(Entity<VgMicrowaveComponent> ent, EntityUid? user)
    {
        if (ent.Comp.AutoMake && ent.Comp.ScanningPower >= 2 && SelectRecipe(ent) != null)
            Cook(ent, user);
    }

    // ---------------------------------------------------------------- recipes (recipe.dm)

    /// <summary>vg13 select_recipe().</summary>
    public VgRecipePrototype? SelectRecipe(Entity<VgMicrowaveComponent> ent) =>
        _recipe.Select(Methods, Reagents(ent, ent.Comp), Contents(ent, ent.Comp).ContainedEntities);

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

    private Entity<SolutionComponent>? OwnSolution(Entity<VgMicrowaveComponent> ent) =>
        _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _) ? soln : null;

    private EntityUid Fail(Entity<VgMicrowaveComponent> ent) =>
        _recipe.Fail(Contents(ent, ent.Comp), OwnSolution(ent), Transform(ent).Coordinates);

    private EntityUid MakeFood(Entity<VgMicrowaveComponent> ent, VgRecipePrototype recipe) =>
        _recipe.MakeFood(recipe, Contents(ent, ent.Comp), OwnSolution(ent), Transform(ent).Coordinates);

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

    /// <summary>vg13 Topic()'s actions: cook, dispose, reagenttoggle and autotoggle; nothing while it runs.</summary>
    private void OnVgUiAction(Entity<VgMicrowaveComponent> ent, ref VgUiActionEvent args)
    {
        if (ent.Comp.Operating)
            return;

        switch (args.Action)
        {
            case "cook":
                Cook(ent, args.Actor);
                break;
            case "dispose":
                Dispose(ent, args.Actor);
                break;
            case "reagenttoggle":
                ent.Comp.ReagentDisposal = !ent.Comp.ReagentDisposal;
                break;
            case "autotoggle" when ent.Comp.ScanningPower >= 2:
                ent.Comp.AutoMake = !ent.Comp.AutoMake;
                break;
        }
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

    private List<string> ContentsList(Entity<VgMicrowaveComponent> ent) =>
        _recipe.ContentsList(Contents(ent, ent.Comp).ContainedEntities, Reagents(ent, ent.Comp));

    private void UpdateUi(Entity<VgMicrowaveComponent> ent)
    {
        _vgui.Update(ent);
    }

    /// <summary>What vg13 interact() puts on the page.</summary>
    private void OnVgUiData(Entity<VgMicrowaveComponent> ent, ref VgUiDataEvent args)
    {
        var comp = ent.Comp;
        var status = comp.Broken > 0 ? "broken"
            : comp.Operating ? "operating"
            : comp.Dirty >= 100 ? "dirty"
            : "ready";

        string? expected = null;
        var hazard = false;
        var scanning = comp.ScanningPower >= 2;
        if (scanning && status == "ready")
        {
            if (SelectRecipe(ent) is { } recipe)
                expected = _proto.Index(recipe.Result).Name;
            else
                hazard = Contents(ent, comp).ContainedEntities.Any(e => IsElectronic(e) || HasComp<Content.Shared.PowerCell.Components.PowerCellComponent>(e));
        }

        var contents = _recipe.ContentsEntries(Contents(ent, comp).ContainedEntities, Reagents(ent, comp))
            .Select(c => new { c.Name, c.Amount })
            .ToList();
        args.Data = new
        {
            Status = status,
            Contents = contents,
            Expected = expected,
            Hazard = hazard,
            Scanning = scanning,
            comp.AutoMake,
            comp.ReagentDisposal,
        };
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
