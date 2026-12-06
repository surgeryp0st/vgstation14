using System.Linq;
using Content.Server._VG.Chemistry.Machines;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 deep fryers. See <see cref="VgDeepFryerComponent"/>.</summary>
public sealed partial class VgDeepFryerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgChemTemperSystem _temper = default!;
    [Dependency] private VgGrinderSystem _grinder = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);
    private static readonly SoundSpecifier FrySound = new SoundPathSpecifier("/Audio/_VG/Machines/deep_fryer.ogg");
    private static readonly SoundSpecifier DingSound = new SoundPathSpecifier("/Audio/_VG/Machines/ding.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDeepFryerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgDeepFryerComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgDeepFryerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgDeepFryerComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgDeepFryerComponent, SolutionChangedEvent>((Entity<VgDeepFryerComponent> ent, ref SolutionChangedEvent _) => UpdateIcon(ent));
    }

    /// <summary>vg13 initialize(): the mapped oil starts hot if the fryer has power.</summary>
    private void OnMapInit(Entity<VgDeepFryerComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.Container);
        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln) && _power.IsPowered(ent))
            _solutions.SetTemperature(soln.Value, ent.Comp.FryTemperature);
        UpdateIcon(ent);
    }

    private void OnExamined(Entity<VgDeepFryerComponent> ent, ref ExaminedEvent args)
    {
        if (Ingredient(ent) is { } food)
            args.PushMarkup(Loc.GetString("vg-fryer-processing", ("food", food)));
        args.PushMarkup(Loc.GetString("vg-fryer-units", ("units", Oil(ent))));
    }

    public float Oil(Entity<VgDeepFryerComponent> ent)
    {
        return _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution)
            ? solution.Volume.Float()
            : 0f;
    }

    private EntityUid? Ingredient(Entity<VgDeepFryerComponent> ent)
    {
        return _container.TryGetContainer(ent, ent.Comp.Container, out var c) && c.ContainedEntities.Count > 0
            ? c.ContainedEntities[0]
            : null;
    }

    /// <summary>vg13 attackby() and takeIngredient(): food goes in to fry; containers pour in (SS14's transfer).</summary>
    private void OnInteractUsing(Entity<VgDeepFryerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.CookEnd != null)
        {
            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("vg-fryer-busy", ("fryer", ent.Owner)), ent, args.User);
            return;
        }

        // vg13 "transto": glassware and drinks pour into the vat.
        if (_grinder.IsGlassware(args.Used) || HasComp<EdibleComponent>(args.Used) && !_grinder.IsFood(args.Used))
            return;

        args.Handled = true;
        var held = HasComp<MobStateComponent>(args.Used); // vg13 /obj/item/weapon/holder
        if (!held && !_grinder.IsFood(args.Used))
        {
            Refuse(ent, args.User, args.Used, Loc.GetString("vg-fryer-not-food"));
            return;
        }
        if (!_power.IsPowered(ent))
        {
            _popup.PopupEntity(Loc.GetString("vg-fryer-no-power"), ent, args.User);
            return;
        }
        if (Oil(ent) < ent.Comp.MinOil)
        {
            _popup.PopupEntity(Loc.GetString("vg-fryer-no-oil", ("fryer", ent.Owner)), ent, args.User);
            return;
        }

        var name = Name(args.Used);
        if (name.Contains("fried"))
        {
            Refuse(ent, args.User, args.Used, Loc.GetString("vg-fryer-already-fried"));
            return;
        }
        if (name.Contains("grilled"))
        {
            Refuse(ent, args.User, args.Used, Loc.GetString("vg-fryer-already-grilled"));
            return;
        }

        StartFrying(ent, args.Used, args.User);
    }

    private void Refuse(Entity<VgDeepFryerComponent> ent, EntityUid user, EntityUid item, string reason)
    {
        _popup.PopupEntity(Loc.GetString("vg-fryer-refuse", ("item", item), ("fryer", ent.Owner), ("reason", reason)), ent, user);
    }

    public bool StartFrying(Entity<VgDeepFryerComponent> ent, EntityUid food, EntityUid? user)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.Container);
        if (!_container.Insert(food, slot))
            return false;

        ent.Comp.CookEnd = _timing.CurTime + ent.Comp.CookTime;
        if (user != null)
            _popup.PopupEntity(Loc.GetString("vg-fryer-add", ("food", food), ("fryer", ent.Owner)), ent, user.Value);
        _audio.PlayPvs(FrySound, ent);
        UpdateIcon(ent);
        return true;
    }

    /// <summary>vg13 attack_hand() while frying: the food comes back out, unfried.</summary>
    private void OnInteractHand(Entity<VgDeepFryerComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.CookEnd == null || Ingredient(ent) is not { } food)
            return;
        args.Handled = true;

        ent.Comp.CookEnd = null;
        _container.Remove(food, _container.GetContainer(ent, ent.Comp.Container), destination: Transform(args.User).Coordinates);
        _hands.PickupOrDrop(args.User, food);
        _popup.PopupEntity(Loc.GetString("vg-fryer-remove", ("food", food), ("fryer", ent.Owner)), ent, args.User);
        UpdateIcon(ent);
    }

    /// <summary>
    ///     vg13 makeFood(): some of each of the vat's reagents (max(5, w_class * 5) units shared between them) goes into
    ///     the food, which comes out at least 100 C, named "deep fried" and oil-coloured.
    /// </summary>
    private void Finish(Entity<VgDeepFryerComponent> ent)
    {
        ent.Comp.CookEnd = null;
        if (Ingredient(ent) is { } held && HasComp<MobStateComponent>(held))
        {
            FryHeld(ent, held);
        }
        else if (Ingredient(ent) is { } food)
        {
            _container.Remove(food, _container.GetContainer(ent, ent.Comp.Container), destination: Transform(ent).Coordinates);

            if (TryComp<EdibleComponent>(food, out var edible) &&
                _solutions.TryGetSolution(food, edible.Solution, out var foodSoln) &&
                _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var vatSoln, out var vat) &&
                vat.Contents.Count > 0)
            {
                var each = FixedPoint2.New(Math.Max(5f, _grinder.WClass(food) * 5f) / vat.Contents.Count);
                var temperature = vat.Temperature;
                foreach (var reagent in vat.Contents.ToArray())
                {
                    var taken = _solutions.RemoveReagent(vatSoln.Value, reagent.Reagent, FixedPoint2.Min(each, reagent.Quantity));
                    if (taken > 0)
                        _solutions.TryAddReagent(foodSoln.Value, reagent.Reagent, taken, out _, temperature);
                }
                if (foodSoln.Value.Comp.Solution.Temperature < ent.Comp.ReadyTemperature)
                    _solutions.SetTemperature(foodSoln.Value, ent.Comp.ReadyTemperature);
            }

            _meta.SetEntityName(food, Loc.GetString("vg-fryer-fried-name", ("name", Name(food))));
            EnsureComp<VgDeepFriedComponent>(food);
        }

        _audio.PlayPvs(DingSound, ent);
        UpdateIcon(ent);
    }

    /// <summary>
    ///     vg13 makeFood() for anything but food (a held mob): a deepfryholder that looks like it, oil-coloured and named
    ///     "deep fried", with the vat's share of reagents; the mob dies and is gone.
    /// </summary>
    private void FryHeld(Entity<VgDeepFryerComponent> ent, EntityUid mob)
    {
        var copy = Spawn(DeepFryHolder, Transform(ent).Coordinates);
        _meta.SetEntityName(copy, Loc.GetString("vg-fryer-fried-name", ("name", Name(mob))));
        var look = EnsureComp<VgFoodCopyComponent>(copy);
        look.Proto = MetaData(mob).EntityPrototype?.ID;
        look.Replace = true;
        look.Color = Color.FromHex("#FFAD33");
        Dirty(copy, look);
        EnsureComp<VgDeepFriedComponent>(copy);

        if (TryComp<EdibleComponent>(copy, out var edible) &&
            _solutions.TryGetSolution(copy, edible.Solution, out var foodSoln) &&
            _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var vatSoln, out var vat) &&
            vat.Contents.Count > 0)
        {
            var each = FixedPoint2.New(Math.Max(5f, _grinder.WClass(mob) * 5f) / vat.Contents.Count);
            // vg13: no hotter than COOKTEMP_HUMANSAFE.
            var temperature = Math.Min(vat.Temperature, HumanSafe);
            foreach (var reagent in vat.Contents.ToArray())
            {
                var taken = _solutions.RemoveReagent(vatSoln.Value, reagent.Reagent, FixedPoint2.Min(each, reagent.Quantity));
                if (taken > 0)
                    _solutions.TryAddReagent(foodSoln.Value, reagent.Reagent, taken, out _, temperature);
            }
        }

        QueueDel(mob);
    }

    private const string DeepFryHolder = "VgFoodDeepfryholder";

    /// <summary>vg13 COOKTEMP_HUMANSAFE.</summary>
    private const float HumanSafe = 359.15f; // BODYTEMP_HEAT_DAMAGE_LIMIT - 1

    private void UpdateIcon(Entity<VgDeepFryerComponent> ent)
    {
        var state = ent.Comp.CookEnd != null ? "fryer_on" : Oil(ent) < ent.Comp.MinOil ? "fryer_empty" : "fryer_off";
        _appearance.SetData(ent, VgDeepFryerVisuals.State, state);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgDeepFryerComponent>();
        while (query.MoveNext(out var uid, out var fryer))
        {
            if (fryer.CookEnd is { } end && now >= end)
                Finish((uid, fryer));

            if (now < fryer.NextTick)
                continue;
            fryer.NextTick = now + Tick;
            // vg13 process(): heat the oil toward 170 C.
            if (_power.IsPowered(uid))
                _temper.Heat(uid, fryer.HeatPerTick, fryer.FryTemperature);
        }
    }
}
