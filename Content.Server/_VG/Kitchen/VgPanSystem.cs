using System.Linq;
using System.Numerics;
using Content.Server._VG.Chemistry.Machines;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 frying pan and cooktops (pan.dm, cooktop.dm). See <see cref="VgPanComponent"/>.</summary>
public sealed class VgPanSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgChemTemperSystem _temper = default!;
    [Dependency] private VgCookingMachineSystem _cookingMachine = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgRecipeSystem _recipe = default!;

    /// <summary>vg13 SS_WAIT_FAST_OBJECTS.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(0.5);
    private const float DefaultCookTime = 10;
    private const float Pixel = 1f / 32f;
    private const string Table = "TableBase";
    private static readonly SoundSpecifier Frying = new SoundPathSpecifier("/Audio/_VG/Effects/frying.ogg");
    private static readonly SoundSpecifier Slosh = new SoundPathSpecifier("/Audio/_VG/Effects/slosh.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPanComponent, ComponentInit>((uid, comp, _) => Contents((uid, comp)));
        SubscribeLocalEvent<VgPanComponent, MapInitEvent>((uid, comp, _) => UpdateVisuals((uid, comp)));
        SubscribeLocalEvent<VgPanComponent, SolutionChangedEvent>(OnSolutionChanged);
        SubscribeLocalEvent<VgPanComponent, EntInsertedIntoContainerMessage>(OnContentsChanged);
        SubscribeLocalEvent<VgPanComponent, EntRemovedFromContainerMessage>(OnContentsChanged);
        SubscribeLocalEvent<VgPanComponent, InteractUsingEvent>(OnInteractUsing, before: new[] { typeof(VgCookingMachineSystem) });
        SubscribeLocalEvent<VgPanComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgPanComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgPanComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<VgPanComponent, AfterInteractEvent>(OnAfterInteract, before: new[] { typeof(SolutionTransferSystem) });
        SubscribeLocalEvent<VgPanComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<VgPanComponent, ThrowDoHitEvent>(OnThrowHit);
        SubscribeLocalEvent<VgPanComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<VgPanComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgPanComponent, GetDumpableVerbEvent>((uid, _, args) => args.Verb = Loc.GetString("vg-pan-dump-verb", ("pan", uid)));
        SubscribeLocalEvent<VgPanComponent, DumpEvent>(OnDump);

        SubscribeLocalEvent<VgCooktopComponent, InteractUsingEvent>(OnCooktopInteractUsing, before: new[] { typeof(VgCookingMachineSystem) });
        SubscribeLocalEvent<VgCooktopComponent, InteractHandEvent>(OnCooktopInteractHand, before: new[] { typeof(VgCookingMachineSystem) });
        SubscribeLocalEvent<VgCooktopComponent, ExaminedEvent>(OnCooktopExamined);
    }

    private Container Contents(Entity<VgPanComponent> ent) => _container.EnsureContainer<Container>(ent, ent.Comp.Container);

    private Entity<SolutionComponent>? Reagents(Entity<VgPanComponent> ent) =>
        _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _) ? soln : null;

    /// <summary>vg13 something_in_pan(): the last thing put in.</summary>
    public EntityUid? Top(EntityUid pan)
    {
        if (!TryComp<VgPanComponent>(pan, out var comp))
            return null;
        var contents = Contents((pan, comp)).ContainedEntities;
        return contents.Count > 0 ? contents[^1] : null;
    }

    private bool HasAnything(Entity<VgPanComponent> ent) =>
        Contents(ent).Count > 0 || Reagents(ent) is { } soln && soln.Comp.Solution.Volume > 0;

    /// <summary>vg13 is_on_someones_head().</summary>
    private EntityUid? Wearer(EntityUid pan)
    {
        if (!_container.TryGetContainingContainer(pan, out var container) || !_inventory.TryGetSlotEntity(container.Owner, "head", out var head) || head != pan)
            return null;
        return container.Owner;
    }

    // ---------------------------------------------------------------- contents

    /// <summary>vg13 on_reagent_change(): a change in what's in it (not just heat) starts the cooking over.</summary>
    private void OnSolutionChanged(Entity<VgPanComponent> ent, ref SolutionChangedEvent args)
    {
        if (Reagents(ent) is not { } own || own.Owner != args.Solution.Owner)
            return;
        var key = string.Join(';', args.Solution.Comp.Solution.Contents.Select(r => $"{r.Reagent.Prototype}={r.Quantity}"));
        if (key == ent.Comp.ReagentKey)
            return;
        ent.Comp.ReagentKey = key;
        Reboot(ent, null);
        UpdateVisuals(ent);
    }

    private void OnContentsChanged<T>(Entity<VgPanComponent> ent, ref T args) where T : ContainerModifiedMessage
    {
        if (args.Container.ID != ent.Comp.Container)
            return;
        Reboot(ent, ent.Comp.Chef);
        UpdateVisuals(ent);
    }

    /// <summary>vg13 attackby(): ingredients go in, plant bags empty into it; containers pour in through SS14's transfer.</summary>
    private void OnInteractUsing(Entity<VgPanComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || Wearer(ent) != null)
            return;
        var used = args.Used;
        var user = args.User;

        if (HasComp<VgGrabItemComponent>(used))
        {
            args.Handled = true;
            _vgPopup.Self(user, Loc.GetString("vg-pan-grab", ("victim", Comp<VgGrabItemComponent>(used).Victim), ("pan", ent.Owner)), null);
            return;
        }

        if (HasComp<StorageComponent>(used) || _solutions.TryGetDrainableSolution(used, out _, out _) && !Acceptable(used))
            return;

        args.Handled = true;
        if (!Acceptable(used))
        {
            _vgPopup.Self(user, Loc.GetString("vg-pan-no-idea", ("item", used)), null);
            return;
        }
        Add(ent, used, user);
    }

    /// <summary>vg13 acceptable_items: pan recipe ingredients, utensils, PDAs, pAI and AI cards, cells and circuit boards.</summary>
    private bool Acceptable(EntityUid item)
    {
        return _recipe.AcceptableItem(Content.Shared._VG.Kitchen.VgCookingMethod.Pan, item) ||
               HasComp<Content.Shared.Nutrition.Components.UtensilComponent>(item) ||
               HasComp<Content.Shared.PDA.PdaComponent>(item) ||
               HasComp<Content.Shared.PowerCell.Components.PowerCellComponent>(item) ||
               HasComp<Content.Shared.Construction.Components.MachineBoardComponent>(item) ||
               HasComp<Content.Shared.Construction.Components.ComputerBoardComponent>(item);
    }

    public bool Add(Entity<VgPanComponent> ent, EntityUid item, EntityUid? user)
    {
        var contents = Contents(ent);
        if (contents.Count >= ent.Comp.Limit)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-pan-full", ("pan", ent.Owner)), null);
            return false;
        }

        // vg13: one off a stack.
        if (TryComp<StackComponent>(item, out var stack) && stack.Count > 1)
        {
            var one = _stack.Split((item, stack), 1, Transform(ent).Coordinates);
            if (one == null)
                return false;
            item = one.Value;
        }
        else if (user != null && _hands.IsHolding(user.Value, item) && !_hands.TryDrop(user.Value, item))
        {
            return false;
        }

        ent.Comp.Chef = user;
        if (!_container.Insert(item, contents))
            return false;
        if (user != null)
        {
            _vgPopup.Visible(user.Value, Loc.GetString("vg-pan-add-others", ("user", user.Value), ("item", item), ("pan", ent.Owner)),
                Loc.GetString("vg-pan-add", ("item", item), ("pan", ent.Owner)), null);
        }
        return true;
    }

    /// <summary>vg13: a plant bag gives up its snacks.</summary>
    private void OnDump(Entity<VgPanComponent> ent, ref DumpEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var contents = Contents(ent);
        foreach (var item in args.DumpQueue)
        {
            if (!HasComp<VgFoodComponent>(item) && !HasComp<VgGrownComponent>(item))
                continue;
            if (contents.Count >= ent.Comp.Limit)
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-pan-brim", ("pan", ent.Owner)), null);
                break;
            }
            ent.Comp.Chef = args.User;
            _container.Insert(item, contents);
            args.PlaySound = true;
        }
    }

    private void OnUseInHand(Entity<VgPanComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || Top(ent) == null)
            return;
        args.Handled = true;
        TakeOut(ent, args.User);
    }

    private void OnAltVerbs(Entity<VgPanComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || Top(ent) == null)
            return;
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-pan-verb-take"),
            Act = () => TakeOut(ent, user),
        });
    }

    /// <summary>vg13 empty_contents(): "Dump contents".</summary>
    private void OnVerbs(Entity<VgPanComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_hands.IsHolding(args.User, ent))
            return;
        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-pan-verb-dump"),
            Act = () =>
            {
                if (!HasAnything(ent))
                {
                    _vgPopup.Self(user, Loc.GetString("vg-pan-empty", ("pan", ent.Owner)), null);
                    return;
                }
                Drop(ent, Transform(user).Coordinates, null, user);
            },
        });
    }

    /// <summary>vg13 take_something_out().</summary>
    public void TakeOut(Entity<VgPanComponent> ent, EntityUid user)
    {
        if (Top(ent) is not { } item)
            return;
        ent.Comp.Chef = user;
        _container.Remove(item, Contents(ent), destination: Transform(user).Coordinates);
        _hands.PickupOrDrop(user, item);
        _vgPopup.Self(user, Loc.GetString("vg-pan-take", ("item", item), ("pan", ent.Owner)), null);
    }

    // ---------------------------------------------------------------- dumping and splashing

    /// <summary>vg13 afterattack(): onto a floor, a mob, or (on disarm intent) a table it dumps out.</summary>
    private void OnAfterInteract(Entity<VgPanComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;
        var intent = CompOrNull<VgIntentComponent>(args.User)?.Intent;

        if (args.Target is { } target)
        {
            if (HasComp<MobStateComponent>(target))
            {
                var had = HasAnything(ent);
                Drop(ent, Transform(target).Coordinates, target, args.User);
                // vg13 attack(): with something in it on help intent, it only splashes.
                args.Handled = had && intent == VgIntent.Help;
                return;
            }

            if (intent == VgIntent.Disarm && _recipe.IsA(target, Table) && HasAnything(ent))
            {
                args.Handled = true;
                Drop(ent, Transform(target).Coordinates, target, args.User);
            }

            // Anything else gets poured into by SS14's transfer, except cooktops (handled by the cooktop).
            return;
        }

        if (!args.ClickLocation.IsValid(EntityManager) || !HasAnything(ent))
            return;
        args.Handled = true;
        Drop(ent, args.ClickLocation, null, args.User);
    }

    /// <summary>vg13 attack() then afterattack(): the contents spill over who it hit.</summary>
    private void OnMeleeHit(Entity<VgPanComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || !HasAnything(ent))
            return;
        foreach (var hit in args.HitEntities)
        {
            if (!HasComp<MobStateComponent>(hit))
                continue;
            Drop(ent, Transform(hit).Coordinates, hit, args.User);
            break;
        }
    }

    /// <summary>vg13 throw_impact(): onto a mob it hits.</summary>
    private void OnThrowHit(Entity<VgPanComponent> ent, ref ThrowDoHitEvent args)
    {
        if (HasComp<MobStateComponent>(args.Target) && HasAnything(ent))
            Drop(ent, Transform(args.Target).Coordinates, args.Target, null);
    }

    /// <summary>vg13 equipped(): worn on the head, it's upside down and pours itself over the wearer.</summary>
    private void OnEquipped(Entity<VgPanComponent> ent, ref GotEquippedEvent args)
    {
        ent.Comp.Chef = args.EquipTarget;
        if (args.Slot != "head" || !HasAnything(ent))
            return;
        Drop(ent, Transform(args.EquipTarget).Coordinates, args.EquipTarget, null);
    }

    /// <summary>
    ///     vg13 drop_ingredients(): the reagents splash onto the target (the rest onto the floor) and the ingredients land
    ///     around it.
    /// </summary>
    public bool Drop(Entity<VgPanComponent> ent, EntityCoordinates coords, EntityUid? target, EntityUid? user)
    {
        if (!HasAnything(ent))
            return false;
        var hasItems = Contents(ent).Count > 0;

        if (Reagents(ent) is { } soln && soln.Comp.Solution.Volume > 0)
        {
            var splash = _solutions.SplitSolution(soln, soln.Comp.Solution.Volume);
            if (splash.Volume >= 10)
                _audio.PlayPvs(Slosh, coords);
            if (target != null)
                _reactive.DoEntityReaction(target.Value, splash, ReactionMethod.Touch);
            _puddle.TrySpillAt(coords, splash, out _);
        }

        foreach (var item in Contents(ent).ContainedEntities.ToList())
        {
            _container.Remove(item, Contents(ent), destination: coords);
            _transform.SetCoordinates(item, coords.Offset(new Vector2(_random.Next(-5, 6), _random.Next(-5, 6)) * Pixel));
        }

        var verb = user == null ? "spills" : !hasItems ? (target != null ? "splashes" : "pours") : target != null && _recipe.IsA(target.Value, Table) ? "empties" : "dumps";
        if (user != null)
        {
            var onto = target != null && target != user;
            _vgPopup.Visible(user.Value,
                Loc.GetString("vg-pan-drop-others", ("user", user.Value), ("verb", verb), ("pan", ent.Owner), ("target", target ?? user.Value), ("onto", onto ? "other" : target == user ? "self" : "none")),
                Loc.GetString("vg-pan-drop-self", ("verb", verb), ("pan", ent.Owner), ("target", target ?? user.Value), ("onto", onto ? "other" : target == user ? "self" : "none")), null);
        }
        else if (target != null)
        {
            _vgPopup.Visible(target.Value, Loc.GetString("vg-pan-spill-onto-others", ("pan", ent.Owner), ("target", target.Value)),
                Loc.GetString("vg-pan-spill-onto-self", ("pan", ent.Owner)), null);
        }
        else
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-pan-spill-out", ("pan", ent.Owner)), null, null);
        }

        StopCooking(ent);
        Reboot(ent, null);
        return true;
    }

    // ---------------------------------------------------------------- examine

    private void OnExamined(Entity<VgPanComponent> ent, ref ExaminedEvent args)
    {
        if (Wearer(ent) is { } wearer)
        {
            args.PushMarkup(wearer == args.Examiner
                ? Loc.GetString("vg-pan-examine-drying-self")
                : Loc.GetString("vg-pan-examine-drying", ("wearer", wearer)));
            return;
        }

        if (!args.IsInDetailsRange)
            return;
        if (!HasAnything(ent))
        {
            args.PushMarkup(Loc.GetString("vg-pan-examine-empty"));
            return;
        }

        args.PushMarkup(Loc.GetString("vg-pan-examine-contains"));
        foreach (var line in ContentsLines(ent))
            args.PushMarkup(line);
    }

    private List<string> ContentsLines(Entity<VgPanComponent> ent) =>
        _recipe.ContentsList(Contents(ent).ContainedEntities, Reagents(ent)?.Comp.Solution);

    // ---------------------------------------------------------------- cooktops (cooktop.dm)

    private void OnCooktopInteractUsing(Entity<VgCooktopComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<VgPanComponent>(args.Used, out var pan))
            return;
        args.Handled = true;

        if (Vessel(ent) is { } vessel)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-cooktop-occupied", ("vessel", vessel)), null);
            return;
        }

        // vg13 can_receive_cookvessel(): a cooking machine that's busy won't take it.
        if (TryComp<VgCookingMachineComponent>(ent, out var machine) && machine.Active)
            return;

        var coords = Transform(ent).Coordinates.Offset(ent.Comp.Offset * Pixel);
        if (!_hands.TryDrop(args.User, args.Used, coords))
            return;
        _transform.SetLocalRotation(args.Used, Angle.Zero);
        StartCooking((args.Used, pan), ent);
    }

    /// <summary>vg13 cooktop on_attackhand(): the pan comes off into your hand.</summary>
    private void OnCooktopInteractHand(Entity<VgCooktopComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || Vessel(ent) is not { } vessel)
            return;
        args.Handled = true;
        if (_hands.TryPickupAnyHand(args.User, vessel) && TryComp<VgPanComponent>(vessel, out var pan))
        {
            pan.Chef = args.User;
            StopCooking((vessel, pan));
        }
    }

    private void OnCooktopExamined(Entity<VgCooktopComponent> ent, ref ExaminedEvent args)
    {
        if (Vessel(ent) is not { } vessel || !TryComp<VgPanComponent>(vessel, out var pan))
            return;
        if (!args.IsInDetailsRange)
        {
            args.PushMarkup(Loc.GetString("vg-cooktop-examine", ("vessel", vessel)));
            return;
        }

        if (!HasAnything((vessel, pan)))
        {
            args.PushMarkup(Loc.GetString("vg-cooktop-examine-empty", ("vessel", vessel)));
            return;
        }
        args.PushMarkup(Loc.GetString("vg-cooktop-examine-contains", ("vessel", vessel)));
        foreach (var line in ContentsLines((vessel, pan)))
            args.PushMarkup(line);
    }

    /// <summary>The pan on the cooktop, if it's still sitting there.</summary>
    private EntityUid? Vessel(Entity<VgCooktopComponent> ent)
    {
        if (ent.Comp.Vessel is not { } vessel)
            return null;
        if (!TerminatingOrDeleted(vessel) && OnTop(vessel, ent))
            return vessel;

        if (TryComp<VgPanComponent>(vessel, out var pan))
            StopCooking((vessel, pan));
        ent.Comp.Vessel = null;
        return null;
    }

    private bool OnTop(EntityUid vessel, EntityUid cooktop)
    {
        if (_container.IsEntityInContainer(vessel))
            return false;
        var a = Transform(vessel);
        var b = Transform(cooktop);
        return a.ParentUid == b.ParentUid && (a.LocalPosition - b.LocalPosition).Length() < 0.5f;
    }

    /// <summary>vg13 cook_start().</summary>
    private void StartCooking(Entity<VgPanComponent> pan, Entity<VgCooktopComponent> cooktop)
    {
        cooktop.Comp.Vessel = pan;
        pan.Comp.Cooktop = cooktop;
        pan.Comp.NextTick = _timing.CurTime + Tick;
        pan.Comp.Burned = false;
        pan.Comp.Recipe = Select(pan)?.ID;
        if (TryComp<VgCookingMachineComponent>(cooktop, out var machine))
            _cookingMachine.SetCooktopActive((cooktop, machine), true);
        var ev = new VgCooktopVesselEvent(true);
        RaiseLocalEvent(cooktop, ref ev);
    }

    /// <summary>vg13 cook_stop(): the progress is kept unless something is added or taken out.</summary>
    private void StopCooking(Entity<VgPanComponent> pan)
    {
        pan.Comp.Burned = false;
        if (pan.Comp.Cooktop is not { } cooktop)
            return;
        pan.Comp.Cooktop = null;
        if (TryComp<VgCooktopComponent>(cooktop, out var top) && top.Vessel == pan.Owner)
            top.Vessel = null;
        if (TryComp<VgCookingMachineComponent>(cooktop, out var machine))
            _cookingMachine.SetCooktopActive((cooktop, machine), false);
        var ev = new VgCooktopVesselEvent(false);
        RaiseLocalEvent(cooktop, ref ev);
    }

    // ---------------------------------------------------------------- cooking

    private VgRecipePrototype? Select(Entity<VgPanComponent> ent) =>
        _recipe.Select(VgCookingMethod.Pan, Reagents(ent)?.Comp.Solution, Contents(ent).ContainedEntities);

    /// <summary>vg13 cook_reboot(): something changed, so the cooking starts over.</summary>
    private void Reboot(Entity<VgPanComponent> ent, EntityUid? chef)
    {
        ent.Comp.Progress = 0;
        if (chef != null)
            ent.Comp.Chef = chef;
        ent.Comp.Recipe = Select(ent)?.ID;
    }

    private bool CanCook(EntityUid cooktop, VgCooktopComponent comp)
    {
        if (comp.NeedsPower && !_power.IsPowered(cooktop))
            return false;
        var ev = new VgCooktopCanCookEvent();
        RaiseLocalEvent(cooktop, ref ev);
        return !ev.Cancelled;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgPanComponent>();
        while (query.MoveNext(out var uid, out var pan))
        {
            if (pan.Cooktop is not { } cooktop || now < pan.NextTick)
                continue;
            pan.NextTick = now + Tick;
            var ent = (uid, pan);

            // vg13 process(): off its cooktop it stops.
            if (!TryComp<VgCooktopComponent>(cooktop, out var top) || !OnTop(uid, cooktop))
            {
                StopCooking(ent);
                if (top != null && top.Vessel == uid)
                    top.Vessel = null;
                continue;
            }

            if (!CanCook(cooktop, top))
                continue;
            Process(ent, (cooktop, top));
        }
    }

    /// <summary>vg13 process(): heat the reagents and the ingredients; when the time's up, the dish (or a mess).</summary>
    private void Process(Entity<VgPanComponent> ent, Entity<VgCooktopComponent> cooktop)
    {
        var contents = Contents(ent);
        var hasItems = contents.Count > 0;
        var hasReagents = Reagents(ent) is { } soln && soln.Comp.Solution.Volume > 0;
        var temperature = cooktop.Comp.Temperature;
        var energy = cooktop.Comp.Energy;

        if (hasReagents)
            _temper.Heat(ent, energy, temperature);
        foreach (var item in contents.ContainedEntities)
            _temper.Heat(item, energy / contents.Count, temperature);

        ent.Comp.Progress += (float) Tick.TotalSeconds * ent.Comp.SpeedMultiplier;
        var recipe = ent.Comp.Recipe is { } id && _proto.TryIndex(id, out var r) ? r : null;
        if (ent.Comp.Progress >= (recipe?.Time ?? DefaultCookTime) && !ent.Comp.Burned)
        {
            ent.Comp.Progress = 0;
            var coords = Transform(ent).Coordinates;
            EntityUid? cooked = null;
            if (recipe != null)
            {
                cooked = _recipe.MakeFood(recipe, contents, Reagents(ent), coords);
                _vgPopup.Visible(ent, Loc.GetString("vg-pan-done", ("food", cooked.Value)), null, null);
                _audio.PlayPvs(Frying, ent);
            }
            else if (hasItems)
            {
                // Just reagents don't burn: the pan can heat them.
                cooked = _recipe.Fail(contents, Reagents(ent), coords);
                ent.Comp.Burned = true;
            }

            if (cooked != null)
                _recipe.WarmUp(cooked.Value);
            if (hasItems || hasReagents)
                ent.Comp.Recipe = Select(ent)?.ID;
            UpdateVisuals(ent);
        }

        // vg13 try_hotspot_expose(): it can light what's in the air.
        var xform = Transform(ent);
        if (xform.GridUid is { } grid)
            _atmos.HotspotExpose(grid, _transform.GetGridTilePositionOrDefault((ent, xform)), temperature, 500, ent);
    }

    // ---------------------------------------------------------------- visuals

    /// <summary>vg13 update_icon(): the filling by fifths, and the ingredients at half size.</summary>
    private void UpdateVisuals(Entity<VgPanComponent> ent)
    {
        var fill = (string?) null;
        var color = Color.White;
        if (Reagents(ent) is { } soln && soln.Comp.Solution.Volume > 0)
        {
            var percent = (int) MathF.Round(soln.Comp.Solution.Volume.Float() / soln.Comp.Solution.MaxVolume.Float() * 100);
            fill = percent switch
            {
                < 20 => "pan20",
                < 40 => "pan40",
                < 60 => "pan60",
                < 80 => "pan80",
                _ => "pan100",
            };
            color = soln.Comp.Solution.GetColor(_proto);
        }

        ent.Comp.Fill = fill;
        ent.Comp.FillColor = color;
        ent.Comp.Shown = Contents(ent).ContainedEntities
            .Select(e => MetaData(e).EntityPrototype?.ID)
            .Where(e => e != null)
            .Select(e => new EntProtoId(e!))
            .ToList();
        Dirty(ent);
    }
}
