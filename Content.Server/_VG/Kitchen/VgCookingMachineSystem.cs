using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.VGUI;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared._VG.VGUI;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 cooking machines other than the deep fryer. See <see cref="VgCookingMachineComponent"/>.</summary>
public sealed class VgCookingMachineSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgCampfireSystem _campfire = default!;
    [Dependency] private VgCustomizableSystem _custom = default!;
    [Dependency] private VgGrinderSystem _grinder = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string ModePrefix = "mode:";
    private const string Cereal = "VgFoodCereal";
    private const string SugarHolder = "VgFoodDeepfryholder";
    private const string Nutriment = "Nutriment";

    /// <summary>vg13 COOKTEMP_READY.</summary>
    private const float ReadyTemperature = 373.15f;

    /// <summary>vg13 grill apply_color() at a third and two thirds of the way.</summary>
    private static readonly Color[] GrillColors = { Color.FromHex("#C28566"), Color.FromHex("#A34719") };

    /// <summary>vg13 confectionator's colour matrix adds 0.18, 0.08, 0.08: a pink sugar tint.</summary>
    private static readonly Color SugarColor = Color.FromHex("#FFE4E4");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCookingMachineComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgCookingMachineComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgCookingMachineComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCookingMachineComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgCookingMachineComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgCookingMachineComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgCookingMachineComponent, SolutionChangedEvent>((Entity<VgCookingMachineComponent> ent, ref SolutionChangedEvent _) => UpdateIcon(ent));
    }

    private void OnMapInit(Entity<VgCookingMachineComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.Container);
        UpdateIcon(ent);
    }

    private ContainerSlot Slot(Entity<VgCookingMachineComponent> ent) =>
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.Container);

    public EntityUid? Ingredient(Entity<VgCookingMachineComponent> ent) => Slot(ent).ContainedEntity;

    public float Reagents(Entity<VgCookingMachineComponent> ent)
    {
        return ent.Comp.Solution != null && _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution)
            ? solution.Volume.Float()
            : 0f;
    }

    private VgCookMode Mode(VgCookingMachineComponent comp) =>
        comp.PressModes.Count > 0 ? comp.PressModes[comp.PressMode].Mode : comp.Mode;

    private List<EntProtoId> Choices(VgCookingMachineComponent comp) =>
        comp.PressModes.Count > 0 ? comp.PressModes[comp.PressMode].Choices : comp.Choices;

    private void OnExamined(Entity<VgCookingMachineComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Active && Ingredient(ent) is { } food)
            args.PushMarkup(Loc.GetString("vg-cook-processing", ("food", food)));
        if (ent.Comp.Solution != null)
            args.PushMarkup(Loc.GetString("vg-cook-units", ("units", Reagents(ent))));
    }

    /// <summary>vg13 attackby() and takeIngredient().</summary>
    private void OnInteractUsing(Entity<VgCookingMachineComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        if (ent.Comp.Active || ent.Comp.CooktopActive)
        {
            args.Handled = true;
            _vgPopup.Self(user, Loc.GetString("vg-cook-busy", ("machine", ent.Owner)), null);
            return;
        }

        if (!_power.IsPowered(ent))
        {
            args.Handled = true;
            _vgPopup.Self(user, Loc.GetString("vg-cook-no-power"), null);
            return;
        }

        if (ent.Comp.MinReagent > 0 && Reagents(ent) < ent.Comp.MinReagent)
        {
            args.Handled = true;
            if (ent.Comp.NotEnoughMessage is { } notEnough)
                _vgPopup.Self(user, Loc.GetString(notEnough, ("machine", ent.Owner)), null);
            return;
        }

        var reason = Validate(ent, args.Used);
        // vg13 "transto": reagent containers pour in (SS14's transfer does that).
        if (reason == "transto")
            return;
        args.Handled = true;

        if (reason != null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-cook-refuse", ("item", args.Used), ("machine", ent.Owner), ("reason", Loc.GetString(reason))), null);
            return;
        }

        if (Mode(ent.Comp) == VgCookMode.Make && Choices(ent.Comp).Count > 0)
        {
            AskChoice(ent, args.Used, user);
            return;
        }

        Start(ent, args.Used, user, null);
    }

    /// <summary>vg13 validateIngredient(): null if it can go in, "transto" to pour it in, or why not.</summary>
    public string? Validate(Entity<VgCookingMachineComponent> ent, EntityUid item)
    {
        var comp = ent.Comp;
        string? reason;
        if (HasComp<VgGrabItemComponent>(item))
            return "vg-cook-wont-fit";

        if (Mode(comp) == VgCookMode.Sugar)
        {
            reason = _grinder.WClass(item) < 4 ? null : "vg-cook-cant-replicate";
        }
        else if (comp.GrownOnly)
        {
            reason = HasComp<VgGrownComponent>(item) ? null : "vg-cook-not-grown";
        }
        else if (!comp.Recursive && HasComp<VgCustomizableComponent>(item))
        {
            return "vg-cook-topological";
        }
        // vg13 /obj/item/weapon/holder: a small mob held in the hand cooks like food.
        else if (_custom.IsSnack(item) || _grinder.IsFood(item) || HasComp<Content.Shared.Mobs.Components.MobStateComponent>(item))
        {
            reason = null;
        }
        else if (_grinder.IsGlassware(item) || _solutions.TryGetRefillableSolution(item, out _, out _))
        {
            return "transto";
        }
        else if (TryComp<VgOrganItemComponent>(item, out var organ))
        {
            reason = organ.Data is { Robotic: > 0 } ? "vg-cook-prosthetic" : null;
        }
        else
        {
            reason = "vg-cook-not-edible";
        }

        if (reason != null)
            return reason;

        // vg13 spit validateIngredient(): it needs a lit campfire under it.
        if (comp.Spit && _campfire.SpitCampfireCheck(ent) is { } noFire)
            return noFire;

        // vg13 foodNesting.
        var name = Name(item);
        foreach (var nested in comp.Nested)
        {
            if (name.Contains(nested.Word))
                return nested.Message;
        }

        if (comp.NestedChoicesMessage is { } choicesMessage)
        {
            foreach (var choice in Choices(comp))
            {
                if (name.Contains(_proto.Index(choice).Name))
                    return choicesMessage;
            }
        }

        return null;
    }

    private void AskChoice(Entity<VgCookingMachineComponent> ent, EntityUid item, EntityUid user)
    {
        ent.Comp.PendingItem = item;
        ent.Comp.PendingUser = user;
        var choices = Choices(ent.Comp);
        ShowChoices(ent, user, Loc.GetString("vg-cook-select"),
            choices.Select(c => ((string) c.Id, _proto.Index(c).Name)).ToList());
    }

    /// <summary>Opens the choice window (vg13's input() or alert()) for the user.</summary>
    private void ShowChoices(Entity<VgCookingMachineComponent> ent, EntityUid user, string prompt, List<(string, string)> choices)
    {
        ent.Comp.DialogPrompt = prompt;
        ent.Comp.DialogChoices = choices;
        _ui.CloseUi(ent.Owner, VgUiKey.Key, user);
        _vgui.Open(ent, user);
    }

    private void OnVgUiData(Entity<VgCookingMachineComponent> ent, ref VgUiDataEvent args)
    {
        args.Data = new
        {
            Prompt = ent.Comp.DialogPrompt,
            Choices = ent.Comp.DialogChoices.Select(c => new { c.Id, c.Label }).ToList(),
        };
    }

    private void OnVgUiAction(Entity<VgCookingMachineComponent> ent, ref VgUiActionEvent args)
    {
        if (args.Action != "choose" || !args.TryGetString("id", out var id))
            return;
        args.NoUpdate = true;
        var user = args.Actor;
        _ui.CloseUi(ent.Owner, VgUiKey.Key, user);
        if (ent.Comp.Active || !_interaction.InRangeUnobstructed(user, ent.Owner))
            return;

        // vg13 food press alert(): set the shape.
        if (id.StartsWith(ModePrefix))
        {
            if (int.TryParse(id[ModePrefix.Length..], out var mode) && mode >= 0 && mode < ent.Comp.PressModes.Count)
            {
                ent.Comp.PressMode = mode;
                _vgPopup.Self(user, Loc.GetString("vg-cook-press-set", ("machine", ent.Owner),
                    ("mode", Loc.GetString(ent.Comp.PressModes[mode].Name))), null);
            }
            return;
        }

        // vg13 takeIngredient(): it must still be in the hand that offered it.
        if (ent.Comp.PendingUser != user || ent.Comp.PendingItem is not { } item ||
            _hands.GetActiveItem(user) != item ||
            !Choices(ent.Comp).Any(c => c.Id == id) ||
            Validate(ent, item) != null)
        {
            return;
        }

        ent.Comp.PendingItem = null;
        ent.Comp.PendingUser = null;
        Start(ent, item, user, id);
    }

    /// <summary>vg13 takeIngredient() and cook(): the ingredient goes in and cooks for cookTime.</summary>
    public bool Start(Entity<VgCookingMachineComponent> ent, EntityUid item, EntityUid? user, string? choice)
    {
        if (!_container.Insert(item, Slot(ent)))
            return false;

        ent.Comp.Active = true;
        ent.Comp.Stage = 0;
        ent.Comp.CookEnd = _timing.CurTime + ent.Comp.CookTime;
        ent.Comp.PendingItem = null;
        ent.Comp.PendingUser = null;
        if (choice != null)
            EnsureComp<VgCookingChoiceComponent>(item).Choice = choice;
        if (user != null)
            _vgPopup.Self(user.Value, Loc.GetString("vg-cook-add", ("item", item), ("machine", ent.Owner)), null);
        if (ent.Comp.StartSound != null)
            _audio.PlayPvs(ent.Comp.StartSound, ent);
        UpdateIcon(ent);
        return true;
    }

    /// <summary>
    ///     vg13 attack_hand(): while cooking, the ingredient comes back out; a food press that isn't cooking asks for
    ///     its shape.
    /// </summary>
    private void OnInteractHand(Entity<VgCookingMachineComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.Active)
        {
            args.Handled = true;
            ent.Comp.Active = false;
            if (Ingredient(ent) is { } food)
            {
                RemComp<VgCookingChoiceComponent>(food);
                _container.Remove(food, Slot(ent), destination: Transform(args.User).Coordinates);
                _hands.PickupOrDrop(args.User, food);
                _vgPopup.Self(args.User, Loc.GetString("vg-cook-remove", ("item", food), ("machine", ent.Owner)), null);
            }
            UpdateIcon(ent);
            return;
        }

        if (ent.Comp.PressModes.Count == 0)
            return;

        args.Handled = true;
        var modes = ent.Comp.PressModes;
        ShowChoices(ent, args.User, Loc.GetString("vg-cook-press-title"),
            Enumerable.Range(0, modes.Count).Select(i => (ModePrefix + i, Loc.GetString(modes[i].Name))).ToList());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgCookingMachineComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Active)
                continue;

            var ent = (uid, comp);
            // vg13 cook_after(): the ingredient has to stay in.
            if (Ingredient(ent) is not { } food)
            {
                comp.Active = false;
                UpdateIcon(ent);
                continue;
            }

            if (Mode(comp) == VgCookMode.Grill)
            {
                var stage = (int) (3 * (1 - (comp.CookEnd - now) / comp.CookTime));
                while (comp.Stage < Math.Min(stage, GrillColors.Length))
                {
                    EnsureComp<VgDeepFriedComponent>(food).Color = GrillColors[comp.Stage++];
                    Dirty(food, Comp<VgDeepFriedComponent>(food));
                }
            }

            if (now >= comp.CookEnd)
                Finish(ent, food);
        }
    }

    /// <summary>vg13 makeFood().</summary>
    private void Finish(Entity<VgCookingMachineComponent> ent, EntityUid food)
    {
        ent.Comp.Active = false;
        var coords = _transform.GetMapCoordinates(ent);
        _container.Remove(food, Slot(ent), destination: Transform(ent).Coordinates);
        var choice = CompOrNull<VgCookingChoiceComponent>(food)?.Choice;
        RemComp<VgCookingChoiceComponent>(food);
        // vg13 makeFood(): a held mob dies in there (vg13 deletes it from its holder; here the body is what's cooked).
        if (TryComp<Content.Shared.Mobs.Components.MobStateComponent>(food, out var mob))
            _mobState.ChangeMobState(food, Content.Shared.Mobs.MobState.Dead, mob);

        switch (Mode(ent.Comp))
        {
            case VgCookMode.Make:
                if (choice != null)
                    MakeDish(ent, food, choice, coords);
                break;
            case VgCookMode.Cereal:
                MakeCereal(ent, food, coords);
                break;
            case VgCookMode.Grill:
                Grill(ent, food);
                break;
            case VgCookMode.Sugar:
                MakeSugarCopy(ent, food, coords);
                break;
        }

        if (ent.Comp.CookSound != null)
            _audio.PlayPvs(ent.Comp.CookSound, ent);
        UpdateIcon(ent);
    }

    private void MakeDish(Entity<VgCookingMachineComponent> ent, EntityUid food, string choice, MapCoordinates coords)
    {
        var dish = Spawn(choice, coords);
        if (TryComp<VgCustomizableComponent>(dish, out var custom))
        {
            TransferFromMachine(ent, dish, custom.Solution);
            _custom.AddIngredient((dish, custom), food, null);
            Warm(dish, custom.Solution, ent.Comp.CookTemperature);
        }
        else
        {
            QueueDel(food);
        }
    }

    /// <summary>vg13 makeCereal(): a box of "[ingredient] cereal" with the ingredient drawn on it.</summary>
    private void MakeCereal(Entity<VgCookingMachineComponent> ent, EntityUid food, MapCoordinates coords)
    {
        var box = Spawn(Cereal, coords);
        _custom.TransferReagents(food, box);
        TransferFromMachine(ent, box, VgGrownSystem.Solution);
        _meta.SetEntityName(box, Loc.GetString("vg-cook-cereal-name", ("name", Name(food))));
        var copy = EnsureComp<VgFoodCopyComponent>(box);
        copy.Proto = MetaData(food).EntityPrototype?.ID;
        copy.Scale = 0.7f;
        Dirty(box, copy);
        QueueDel(food);
    }

    /// <summary>vg13 grill makeFood(): 10 nutriment more, at least 100 C, named "grilled", and browned.</summary>
    private void Grill(Entity<VgCookingMachineComponent> ent, EntityUid food)
    {
        var solution = VgGrownSystem.Solution;
        TransferFromMachine(ent, food, solution);
        if (_solutions.TryGetSolution(food, solution, out var soln, out var sol))
        {
            if (sol.AvailableVolume < 10)
                _solutions.SetCapacity(soln.Value, sol.MaxVolume + 10 - sol.AvailableVolume);
            _solutions.TryAddReagent(soln.Value, Nutriment, FixedPoint2.New(10), out _);
        }
        Warm(food, solution, ReadyTemperature);

        // vg13 spit makeFood(): "rotisserie [name]", which the grill then leaves alone.
        if (ent.Comp.Spit)
            _meta.SetEntityName(food, Loc.GetString("vg-cook-rotisserie-name", ("name", Name(food))));
        var name = Name(food);
        if (!name.Contains("rotisserie"))
            _meta.SetEntityName(food, Loc.GetString("vg-cook-grilled-name", ("name", name)));
        var fried = EnsureComp<VgDeepFriedComponent>(food);
        fried.Color = GrillColors[^1];
        Dirty(food, fried);
    }

    /// <summary>vg13 confectionator makeFood(): a sugar copy of it; the original comes back out.</summary>
    private void MakeSugarCopy(Entity<VgCookingMachineComponent> ent, EntityUid food, MapCoordinates coords)
    {
        var copy = Spawn(SugarHolder, coords);
        TransferFromMachine(ent, copy, VgGrownSystem.Solution);
        var name = Name(food);
        _meta.SetEntityName(copy, Loc.GetString("vg-cook-sugar-name", ("name", name)));
        _meta.SetEntityDescription(copy, Loc.GetString("vg-cook-sugar-desc", ("name", name)));
        var comp = EnsureComp<VgFoodCopyComponent>(copy);
        comp.Proto = MetaData(food).EntityPrototype?.ID;
        comp.Replace = true;
        comp.Color = SugarColor;
        Dirty(copy, comp);
    }

    /// <summary>
    ///     vg13 transfer_reagents_to_food(): max(5, w_class * 5) units of the machine's reagents, shared between them.
    /// </summary>
    private void TransferFromMachine(Entity<VgCookingMachineComponent> ent, EntityUid food, string foodSolution)
    {
        if (ent.Comp.Solution == null ||
            !_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var machineSoln, out var machine) ||
            machine.Contents.Count == 0 ||
            !_solutions.TryGetSolution(food, foodSolution, out var foodSoln, out var target))
        {
            return;
        }

        var each = FixedPoint2.New(Math.Max(5f, _grinder.WClass(food) * 5f) / machine.Contents.Count);
        var temperature = machine.Temperature;
        foreach (var reagent in machine.Contents.ToArray())
        {
            var taken = FixedPoint2.Min(each, reagent.Quantity);
            if (target.AvailableVolume < taken)
                _solutions.SetCapacity(foodSoln.Value, target.MaxVolume + taken - target.AvailableVolume);
            taken = _solutions.RemoveReagent(machineSoln.Value, reagent.Reagent, taken);
            if (taken > 0)
                _solutions.TryAddReagent(foodSoln.Value, reagent.Reagent, taken, out _, temperature);
        }
    }

    /// <summary>vg13 cooking_temperature: the food comes out at least this hot.</summary>
    private void Warm(EntityUid food, string solution, float temperature)
    {
        if (temperature <= 0 || !_solutions.TryGetSolution(food, solution, out var soln, out var sol))
            return;
        if (sol.Temperature < temperature)
            _solutions.SetTemperature(soln.Value, temperature);
    }

    /// <summary>vg13 on_cook_start() and on_cook_stop() for a pan on top.</summary>
    public void SetCooktopActive(Entity<VgCookingMachineComponent> ent, bool active)
    {
        ent.Comp.CooktopActive = active;
        UpdateIcon(ent);
    }

    private void UpdateIcon(Entity<VgCookingMachineComponent> ent)
    {
        var state = ent.Comp.Active || ent.Comp.CooktopActive
            ? ent.Comp.OnState
            : ent.Comp.EmptyState != null && Reagents(ent) < ent.Comp.MinReagent
                ? ent.Comp.EmptyState
                : ent.Comp.OffState;
        _appearance.SetData(ent, VgCookingMachineVisuals.State, state);
    }
}
