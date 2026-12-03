using Content.Server.Popups;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Stacks;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Examine;
using Robust.Shared.Containers;

namespace Content.Server._VG.Chemistry.Tools;

/// <summary>
///     vg13 mortar.dm. One thing goes in at a time (one sheet off a stack), only what vg13 can crush. Used in hand, it
///     crushes it into the bowl: juice first (5 * sqrt(potency)), else its mortar or grinder amount once, else food and
///     pills pour out what's in them. A screwdriver takes the mortar apart.
/// </summary>
public sealed partial class VgMortarSystem : EntitySystem
{
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private VgGrinderSystem _grinder = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgMortarComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgMortarComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgMortarComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgMortarComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerb);
        SubscribeLocalEvent<VgMortarComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInit(Entity<VgMortarComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Crushable = _container.EnsureContainer<ContainerSlot>(ent, VgMortarComponent.ContainerId);
    }

    private void OnExamined(Entity<VgMortarComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(ent.Comp.Crushable.ContainedEntity is { } item
            ? Loc.GetString("vg-mortar-examine-full", ("item", item))
            : Loc.GetString("vg-mortar-examine-empty"));
    }

    private void OnInteractUsing(Entity<VgMortarComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_tool.HasQuality(args.Used, ent.Comp.DisassembleQuality))
        {
            args.Handled = true;
            var coords = Transform(args.User).Coordinates;
            if (ent.Comp.Crushable.ContainedEntity is { } inside)
                _container.Remove(inside, ent.Comp.Crushable, destination: coords);
            foreach (var part in ent.Comp.Parts)
            {
                Spawn(part, coords);
            }

            QueueDel(ent);
            return;
        }

        if (ent.Comp.Crushable.ContainedEntity != null)
        {
            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("vg-mortar-already-full"), ent, args.User);
            return;
        }

        // vg13: "You can't grind that!", then the item's own use (pouring a beaker in, say).
        if (!_grinder.CanRefine(args.Used))
        {
            _popup.PopupEntity(Loc.GetString("vg-mortar-cannot-grind"), ent, args.User);
            return;
        }

        args.Handled = true;
        var item = args.Used;
        if (TryComp<StackComponent>(item, out var stack) && stack.Count > 1)
        {
            if (_stack.Split((item, stack), 1, Transform(ent).Coordinates, args.User) is not { } one)
                return;
            item = one;
        }

        if (!_container.Insert(item, ent.Comp.Crushable))
            return;

        _popup.PopupEntity(Loc.GetString("vg-mortar-placed", ("item", item), ("mortar", ent.Owner)), ent, args.User);
    }

    private void OnAltVerb(Entity<VgMortarComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Crushable.ContainedEntity is not { } item)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-mortar-take-out"),
            Act = () =>
            {
                _container.Remove(item, ent.Comp.Crushable);
                _hands.PickupOrDrop(user, item);
            },
        });
    }

    private void OnUseInHand(Entity<VgMortarComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Crush(ent, args.User);
    }

    /// <summary>vg13 attack_self().</summary>
    public void Crush(Entity<VgMortarComponent> ent, EntityUid? user)
    {
        if (ent.Comp.Crushable.ContainedEntity is not { } item)
        {
            Popup(ent, user, "vg-mortar-nothing");
            return;
        }

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var bowl, out var solution))
            return;

        if (solution.AvailableVolume <= 0)
        {
            Popup(ent, user, "vg-mortar-no-space");
            return;
        }

        var entry = _grinder.Get(item);
        if (entry is { Juice: { } juice })
        {
            Popup(ent, user, "vg-mortar-juice");
            _grinder.Add(bowl.Value, juice, FixedPoint2.New(_grinder.JuiceAmount(item)));
        }
        else if (entry is { Mortar.Count: > 0 } || entry is { Grind.Count: > 0 })
        {
            Popup(ent, user, "vg-mortar-dust");
            foreach (var (reagent, amount) in entry.Mortar.Count > 0 ? entry.Mortar : entry.Grind)
            {
                _grinder.Add(bowl.Value, reagent, FixedPoint2.New(amount));
                break; // vg13 adds the first reagent only.
            }
        }
        else if (_grinder.IsFood(item) && _grinder.Contents(item) is { } contents)
        {
            // Food, drinks and pills ("generic"): all of it, as far as it fits.
            Popup(ent, user, "vg-mortar-dust");
            var from = contents.Comp.Solution;
            _solutions.TryAddSolution(bowl.Value, _solutions.SplitSolution(contents, FixedPoint2.Min(from.Volume, solution.AvailableVolume)));
        }
        else
        {
            Popup(ent, user, "vg-mortar-nothingness");
        }

        _container.Remove(item, ent.Comp.Crushable);
        QueueDel(item);
    }

    private void Popup(EntityUid mortar, EntityUid? user, string message)
    {
        if (user != null)
            _popup.PopupEntity(Loc.GetString(message), mortar, user.Value);
    }
}
