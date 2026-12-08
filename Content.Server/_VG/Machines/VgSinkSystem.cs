using Content.Shared._VG.Glue;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Fluids.Components;
using Content.Shared.Fluids;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Popups;

namespace Content.Server._VG.Machines;

/// <summary>
///     vg13 /obj/structure/wc/sink attack_hand() and attackby(): washing your hands, and washing an item, under the tap.
///     Washing is clean_act(CLEANLINESS_SPACECLEANER) (blood, glue) and then the reaction of what the sink holds.
///     Filling containers and mops is SS14's.
/// </summary>
public sealed class VgSinkSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgGlueSystem _glue = default!;
    [Dependency] private VgShowerSystem _shower = default!;
    [Dependency] private Robust.Shared.Containers.SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgSinkComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgSinkComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgSinkComponent, VgSinkWashDoAfterEvent>(OnWashed);
    }

    private Solution? Water(Entity<VgSinkComponent> ent)
    {
        return _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution) && solution.Volume > 0
            ? solution
            : null;
    }

    /// <summary>vg13's checks before anything is washed: one at a time, and the tap has to run.</summary>
    private bool Ready(Entity<VgSinkComponent> ent, EntityUid user)
    {
        if (ent.Comp.Busy)
        {
            _popup.Self(user, Loc.GetString("vg-sink-busy"), null, PopupType.SmallCaution);
            return false;
        }

        if (Water(ent) == null)
        {
            var dry = Loc.GetString("vg-sink-dry");
            _popup.Visible(user, dry, dry, null, PopupType.SmallCaution);
            return false;
        }

        return true;
    }

    private void Start(Entity<VgSinkComponent> ent, EntityUid user, EntityUid? item)
    {
        var args = new DoAfterArgs(EntityManager, user, ent.Comp.WashTime, new VgSinkWashDoAfterEvent(), ent, ent, item)
        {
            BreakOnMove = true,
            NeedHand = true,
        };

        if (_doAfter.TryStartDoAfter(args))
            ent.Comp.Busy = true;
    }

    private void OnInteractHand(Entity<VgSinkComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!Ready(ent, args.User))
            return;

        _popup.Self(args.User, Loc.GetString("vg-sink-hands-start"), null, PopupType.Small);
        Start(ent, args.User, null);
    }

    private void OnInteractUsing(Entity<VgSinkComponent> ent, ref InteractUsingEvent args)
    {
        // Containers fill and mops soak (SS14's handling of both).
        if (args.Handled || HasComp<RefillableSolutionComponent>(args.Used) || HasComp<AbsorbentComponent>(args.Used))
            return;

        if (ent.Comp.Busy)
        {
            args.Handled = true;
            _popup.Self(args.User, Loc.GetString("vg-sink-busy"), null, PopupType.SmallCaution);
            return;
        }

        // vg13: an item, washed by someone standing on a turf.
        if (!HasComp<ItemComponent>(args.Used) || _container.IsEntityInContainer(args.User))
            return;

        args.Handled = true;
        if (!Ready(ent, args.User))
            return;

        _popup.Self(args.User, Loc.GetString("vg-sink-item-start", ("item", args.Used)), null, PopupType.Small);
        Start(ent, args.User, args.Used);
    }

    private void OnWashed(Entity<VgSinkComponent> ent, ref VgSinkWashDoAfterEvent args)
    {
        ent.Comp.Busy = false;
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var user = args.User;
        var water = Water(ent);

        if (args.Used is not { } item)
        {
            // vg13 attack_hand(): M.clean_blood() (the hands, or the gloves on them), then the water on the hands.
            _shower.Clean(user);
            if (_inventory.TryGetSlotEntity(user, "gloves", out var gloves))
                _shower.Clean(gloves.Value);

            _popup.Visible(user,
                Loc.GetString("vg-sink-hands-others", ("user", user), ("sink", ent.Owner)),
                Loc.GetString("vg-sink-hands-self", ("sink", ent.Owner)),
                null,
                PopupType.Small);

            if (water != null)
                _reactive.DoEntityReaction(user, water, ReactionMethod.Touch);
            return;
        }

        if (TerminatingOrDeleted(item))
            return;

        _popup.Visible(user,
            Loc.GetString("vg-sink-item-others", ("user", user), ("item", item), ("sink", ent.Owner)),
            Loc.GetString("vg-sink-item-self", ("item", item), ("sink", ent.Owner)),
            null,
            PopupType.Small);

        // vg13 O.clean_act(clean_power): removes blood, unglues.
        _shower.Clean(item);
        _glue.Unglue(item);
        if (water != null)
            _reactive.DoEntityReaction(item, water, ReactionMethod.Touch);
    }
}
