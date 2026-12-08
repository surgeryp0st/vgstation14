using Content.Shared.Popups;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reaction;
using System.Linq;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13 mop afterattack() and clean(): a wet mop used on the floor cleans its tile: the mess goes, and what the mop
///     holds touches the floor as ten times as much (water wets it), for one unit of it. A dry one doesn't. Soap scrubs
///     out one mess (soap.dm), and cleanbots clean up after it (cleanbot.dm).
/// </summary>
public sealed class VgCleanableSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private Content.Shared._VG.Combat.VgCombatSystem _combat = default!;
    [Dependency] private Content.Shared.Chemistry.ReactiveSystem _reactive = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private VgFloorSystem _floor = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly ProtoId<TagPrototype> SoapTag = "Soap";

    /// <summary>
    ///     vg13 get_sfx("mop").
    /// </summary>
    private static readonly SoundSpecifier MopSound = new SoundCollectionSpecifier("VgMop");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCleanableComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCleanableComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<AbsorbentComponent, VgMopEvent>(OnMopFloor);
        SubscribeLocalEvent<TagComponent, AfterInteractEvent>(OnSoapFloor);
    }

    /// <summary>
    ///     vg13 cleanbot clean(): a cleanbot (handless, with a mop built in) that reaches a mess cleans its tile.
    /// </summary>
    private void OnActivate(Entity<VgCleanableComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || HasComp<HandsComponent>(args.User) || !HasComp<AbsorbentComponent>(args.User))
            return;

        args.Handled = true;
        Clean(Transform(ent).Coordinates);
    }

    private void OnInteractUsing(Entity<VgCleanableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // vg13 soap afterattack(): "You scrub the X out."
        if (_tag.HasTag(args.Used, SoapTag))
        {
            args.Handled = true;
            Scrub(args.User, ent);
            return;
        }

        if (!TryComp<AbsorbentComponent>(args.Used, out var mop))
            return;

        args.Handled = true;
        Mop(args.User, (args.Used, mop), Transform(ent).Coordinates);
    }

    /// <summary>
    ///     A mop used on the bare floor (or a mess on it). Containers are left to SS14's mop, which fills and wrings it.
    /// </summary>
    private void OnMopFloor(Entity<AbsorbentComponent> ent, ref VgMopEvent args)
    {
        if (args.Handled)
            return;

        // vg13 mop afterattack() on a mob: slap slap slap, it gets the mop's contents (the hit itself goes on).
        if (args.Target is { } mob && HasComp<Content.Shared.Mobs.Components.MobStateComponent>(mob))
        {
            SplashMob(args.User, ent, mob);
            return;
        }

        // vg13 mop_act() on a mop bucket or janicart: wets the mop.
        if (args.Target is { } source && TryComp<VgMopRefillComponent>(source, out var refill))
        {
            args.Handled = true;
            EntityManager.System<VgJanitorSystem>().WetMop(args.User, ent, (source, refill));
            return;
        }

        if (args.Target is { } target && !HasComp<VgCleanableComponent>(target))
            return;

        args.Handled = true;
        Mop(args.User, ent, args.ClickLocation);
    }

    /// <summary>
    ///     vg13 mop afterattack() on a mob: with a unit or more in it, the mob gets all of it (touch), aimed at the
    ///     user's zone on a human.
    /// </summary>
    public void SplashMob(EntityUid user, Entity<AbsorbentComponent> mop, EntityUid target)
    {
        if (!_solutions.TryGetSolution(mop.Owner, mop.Comp.SolutionName, out var soln, out var solution) || solution.Volume < 1)
            return;

        var message = HasComp<Content.Shared._VG.Body.VgBodyComponent>(target)
            ? Loc.GetString("vg-mop-splash-human", ("user", VgHtml.Escape(Name(user))), ("target", VgHtml.Escape(Name(target))),
                ("zone", Loc.GetString($"vg-limb-{_combat.GetZone(user).Replace('_', '-')}")))
            : Loc.GetString("vg-mop-splash", ("user", VgHtml.Escape(Name(user))), ("target", VgHtml.Escape(Name(target))));
        _vgPopup.Visible(target, VgHtml.ToMarkup(message), null, null, PopupType.MediumCaution);

        var splash = _solutions.SplitSolution(soln.Value, solution.Volume);
        _reactive.DoEntityReaction(target, splash, ReactionMethod.Touch);
    }

    /// <summary>
    ///     vg13 soap afterattack() on a turf: scrubs out one of the messes on it.
    /// </summary>
    private void OnSoapFloor(Entity<TagComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target != null || !_tag.HasTag(ent.Comp, SoapTag) ||
            !_floor.TryFloor(args.ClickLocation, out var tile))
        {
            return;
        }

        args.Handled = true;
        var messes = _floor.OnTile(tile.Value).Where(HasComp<VgCleanableComponent>).ToList();
        if (messes.Count == 0)
        {
            _vgPopup.Self(args.User, VgHtml.ToMarkup(Loc.GetString("vg-soap-nothing")), null);
            return;
        }

        Scrub(args.User, _random.Pick(messes));
    }

    private void Scrub(EntityUid user, EntityUid mess)
    {
        _vgPopup.Self(user, VgHtml.ToMarkup(Loc.GetString("vg-soap-scrub", ("target", VgHtml.Escape(Name(mess))))), null);
        QueueDel(mess);
    }

    /// <summary>
    ///     vg13 mop afterattack() on a turf or mess: "X cleans the floor.", clean(), and one unit of what it holds.
    /// </summary>
    public void Mop(EntityUid user, Entity<AbsorbentComponent> mop, EntityCoordinates coords)
    {
        if (!_solutions.TryGetSolution(mop.Owner, mop.Comp.SolutionName, out var soln, out var solution) || solution.Volume < 1)
        {
            _vgPopup.Self(user, VgHtml.ToMarkup(Loc.GetString("vg-mop-dry")), null);
            return;
        }

        _vgPopup.Visible(user,
            VgHtml.ToMarkup(Loc.GetString("vg-mop-cleans-others", ("user", VgHtml.Escape(Name(user))))),
            VgHtml.ToMarkup(Loc.GetString("vg-mop-cleans-self")),
            null);

        Clean(coords);

        // reagents.reaction(A, TOUCH, 10): "mops magically make chems ten times more efficient".
        if (_floor.TryFloor(coords, out var tile))
        {
            foreach (var (reagent, quantity) in solution.Contents.ToArray())
            {
                if (_proto.TryIndex<ReagentPrototype>(reagent.Prototype, out var proto))
                    proto.ReactionTile(tile.Value, quantity + FixedPoint2.New(10), EntityManager, reagent.Data);
            }
        }

        _audio.PlayPvs(MopSound, mop);

        // vg13 remove_any(1).
        _solutions.SplitSolution(soln.Value, 1);
    }

    /// <summary>vg13 mop clean(): every mess on the tile at <paramref name="coords"/> goes.</summary>
    public void Clean(EntityCoordinates coords)
    {
        if (!_floor.TryFloor(coords, out var tile))
            return;

        foreach (var uid in _floor.OnTile(tile.Value).ToArray())
        {
            if (HasComp<VgCleanableComponent>(uid))
                QueueDel(uid);
        }
    }
}
