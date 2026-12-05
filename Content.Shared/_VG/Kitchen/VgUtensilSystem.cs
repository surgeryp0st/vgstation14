using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Nutrition;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 kitchen.dm utensils: loading a bite of food onto a spoon, spork or fork, and eating it or feeding it to
///     someone. The client only says the click is handled (so SS14's own utensil eating doesn't run); the server does
///     the rest, as eating is server-side here.
/// </summary>
public sealed class VgUtensilSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private Content.Shared._VG.Combat.VgCombatSystem _combat = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private IngestionSystem _ingestion = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgIngestionSystem _vgIngestion = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly SoundSpecifier EatSound = new SoundCollectionSpecifier("eating");
    private static readonly SoundSpecifier DrinkSound = new SoundPathSpecifier("/Audio/Items/drink.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgUtensilComponent, AfterInteractEvent>(OnAfterInteract, before: [typeof(IngestionSystem)]);
        SubscribeLocalEvent<VgUtensilComponent, BeforeRangedInteractEvent>(OnBeforeInteract);
        SubscribeLocalEvent<VgUtensilComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgUtensilComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgUtensilComponent, VgUtensilFeedDoAfterEvent>(OnFeedDoAfter);
    }

    private void OnAfterInteract(Entity<VgUtensilComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (TryComp<EdibleComponent>(target, out var edible) && edible.Edible == IngestionSystem.Food)
        {
            args.Handled = true;
            if (_net.IsServer)
                Load(ent, (target, edible), args.User);
            return;
        }
    }

    /// <summary>vg13 attack() with something loaded: feeding comes before anything else the mob would do with it.</summary>
    private void OnBeforeInteract(Entity<VgUtensilComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<MobStateComponent>(target))
            return;

        if (ent.Comp.Loaded == null)
        {
            // vg13 fork attack(): aimed at the eyes or head, or at yourself, it goes for an eye.
            if (!ent.Comp.Eyestab || target != args.User && !_combat.AimsAtEyes(args.User))
                return;
            args.Handled = true;
            if (_net.IsServer)
                RaiseLocalEvent(ent, new VgEyestabEvent(args.User, target));
            return;
        }

        args.Handled = true;
        if (_net.IsServer)
            TryFeed(ent, args.User, target);
    }

    /// <summary>vg13 attack_self(): eating what's loaded.</summary>
    private void OnUseInHand(Entity<VgUtensilComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || ent.Comp.Loaded == null)
            return;
        args.Handled = true;
        if (_net.IsServer)
            TryFeed(ent, args.User, args.User);
    }

    private void OnExamined(Entity<VgUtensilComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Loaded is { } food)
            args.PushMarkup(Loc.GetString("vg-utensil-examine", ("mouthful", Loc.GetString(ent.Comp.Mouthful)), ("food", food)));
    }

    /// <summary>vg13 is_compatible_utensil() and load_food().</summary>
    public bool Load(Entity<VgUtensilComponent> ent, Entity<EdibleComponent> food, EntityUid user)
    {
        if (!TryComp<UtensilComponent>(ent, out var utensil))
            return false;

        var wants = food.Comp.Utensil;
        var has = utensil.Types;
        if (wants == UtensilType.None)
        {
            _vgPopup.Self(user, Loc.GetString("vg-utensil-barehanded"), user);
            return false;
        }

        // A spork takes either; a fork or a spoon only what it's made for.
        if ((wants & has) == 0)
        {
            _vgPopup.Self(user, Loc.GetString((has & UtensilType.Fork) != 0 ? "vg-utensil-need-spoon" : "vg-utensil-need-fork"), user);
            return false;
        }

        if (HasComp<VgSliceableComponent>(food))
        {
            _vgPopup.Self(user, Loc.GetString("vg-utensil-slice-first", ("food", food.Owner)), user);
            return false;
        }

        if (ent.Comp.Loaded is { } loaded)
        {
            _vgPopup.Self(user, Loc.GetString("vg-utensil-already", ("food", loaded), ("utensil", ent.Owner)), user);
            return false;
        }

        if (_openable.IsClosed(food, user))
        {
            _vgPopup.Self(user, Loc.GetString("vg-utensil-packaging"), user);
            return false;
        }

        if (!_solutions.TryGetSolution(food.Owner, food.Comp.Solution, out var foodSoln, out var foodSolution) ||
            foodSolution.Volume <= FixedPoint2.Zero ||
            !_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _))
        {
            return false;
        }

        var bite = TryComp<VgFoodComponent>(food, out var vgFood) && vgFood.BiteSize is { } size
            ? FixedPoint2.New(size)
            : food.Comp.TransferAmount ?? foodSolution.Volume;
        var finished = foodSolution.Volume <= bite;
        var taken = _solutions.SplitSolution(foodSoln.Value, finished ? foodSolution.Volume : bite);
        _solutions.TryAddSolution(soln.Value, taken);

        ent.Comp.Loaded = Name(food);
        ent.Comp.LoadedProto = MetaData(food).EntityPrototype?.ID;
        // vg13: a spork with something a spoon eats is a spoonful; a spoon is always one.
        ent.Comp.Liquid = (has & UtensilType.Fork) == 0 || (has & UtensilType.Spoon) != 0 && (wants & UtensilType.Spoon) != 0;
        ent.Comp.Color = vgFood?.FillingColor ?? Color.White;
        Dirty(ent);

        // vg13 after_consume(): the last of it is gone.
        if (finished)
        {
            _vgPopup.Visible(user, Loc.GetString("vg-utensil-finish-others", ("user", user), ("food", food.Owner)),
                Loc.GetString("vg-utensil-finish", ("food", food.Owner)), null);
            _ingestion.SpawnTrash(food, user);
            QueueDel(food);
        }

        return true;
    }

    /// <summary>vg13 attack() with something loaded: yourself at once, anyone else after do_mob().</summary>
    public void TryFeed(Entity<VgUtensilComponent> ent, EntityUid user, EntityUid target)
    {
        if (ent.Comp.Loaded is not { } food)
            return;

        // vg13 hasmouth(): a mask or helmet over it stops a mouthful (SS14's own check also wants them within a
        // metre, where the click's reach already decided that).
        var attempt = new IngestionAttemptEvent(SlotFlags.MASK | SlotFlags.HEAD);
        RaiseLocalEvent(target, ref attempt);
        if (attempt.Cancelled)
        {
            if (attempt.Blocker is { } blocker)
                _vgPopup.Self(user, Loc.GetString("ingestion-remove-mask", ("entity", blocker)), user);
            return;
        }

        var mouthful = Loc.GetString(ent.Comp.Mouthful);
        if (target == user)
        {
            _vgPopup.Visible(user, Loc.GetString("vg-utensil-eat-others", ("user", user), ("mouthful", mouthful), ("food", food)),
                Loc.GetString("vg-utensil-eat", ("mouthful", mouthful), ("food", food)), null);
            Feed(ent, user);
            return;
        }

        _vgPopup.Visible(user, Loc.GetString("vg-utensil-feed-start", ("user", user), ("target", target), ("mouthful", mouthful), ("food", food)),
            Loc.GetString("vg-utensil-feed-start-self", ("target", target), ("mouthful", mouthful), ("food", food)), null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.FeedTime, new VgUtensilFeedDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnFeedDoAfter(Entity<VgUtensilComponent> ent, ref VgUtensilFeedDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || ent.Comp.Loaded is not { } food)
            return;
        args.Handled = true;
        var mouthful = Loc.GetString(ent.Comp.Mouthful);
        _vgPopup.Visible(args.User, Loc.GetString("vg-utensil-feed", ("user", args.User), ("target", target), ("mouthful", mouthful), ("food", food)),
            Loc.GetString("vg-utensil-feed-self", ("target", target), ("mouthful", mouthful), ("food", food)), null);
        Feed(ent, target);
    }

    /// <summary>vg13 feed_to(): the sound, and what's on it into the mob.</summary>
    private void Feed(Entity<VgUtensilComponent> ent, EntityUid target)
    {
        _audio.PlayPvs(ent.Comp.Liquid ? DrinkSound : EatSound, target, AudioParams.Default.WithVolume(-6f));
        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out var solution) && solution.Volume > 0)
        {
            var taken = _solutions.SplitSolution(soln.Value, solution.Volume);
            _vgIngestion.TryIngest(target, taken);
        }

        ent.Comp.Loaded = null;
        ent.Comp.LoadedProto = null;
        Dirty(ent);
    }
}

/// <summary>
///     vg13 /obj/item/proc/eyestab(): raised (server-side) on the item <see cref="User"/> stabs at <see cref="Target"/>'s
///     eyes with; see VgEyestabSystem.
/// </summary>
public sealed class VgEyestabEvent(EntityUid user, EntityUid target) : EntityEventArgs
{
    public readonly EntityUid User = user;
    public readonly EntityUid Target = target;
}
