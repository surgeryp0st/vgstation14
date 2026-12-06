using System.Linq;
using Content.Server.Popups;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Server._VG.Chemistry.Tools;

/// <summary>
///     vg13 centrifuge.dm. An empty open container goes in as a passive one, a filled one as the active one (only one).
///     Flushing (alt-click) moves the active container's reagents, one reagent into each passive container in turn, and
///     spits each filled container out; what's left with no containers to take it goes down the drain, and the emptied
///     active container plops out. A hand click takes everything out; a crowbar pries the rods out, leaving the toilet.
/// </summary>
public sealed partial class VgCentrifugeSystem : EntitySystem
{
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private OpenableSystem _openable = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCentrifugeComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgCentrifugeComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCentrifugeComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgCentrifugeComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerb);
        SubscribeLocalEvent<VgCentrifugeComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInit(Entity<VgCentrifugeComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Cans = _container.EnsureContainer<Container>(ent, VgCentrifugeComponent.CansId);
        ent.Comp.Active = _container.EnsureContainer<ContainerSlot>(ent, VgCentrifugeComponent.ActiveId);
    }

    private void OnExamined(Entity<VgCentrifugeComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-centrifuge-examine",
            ("count", ent.Comp.Cans.ContainedEntities.Count),
            ("active", ent.Comp.Active.ContainedEntity != null)));
    }

    private Entity<SolutionComponent>? Solution(EntityUid item)
    {
        return _solutions.TryGetFitsInDispenser(item, out var soln, out _) ? soln : null;
    }

    private void OnInteractUsing(Entity<VgCentrifugeComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        if (_tool.HasQuality(args.Used, ent.Comp.PryQuality))
        {
            args.Handled = true;
            Eject(ent);
            var xform = Transform(ent);
            foreach (var part in ent.Comp.Parts)
            {
                var spawned = Spawn(part, xform.Coordinates);
                Transform(spawned).LocalRotation = xform.LocalRotation;
            }

            _popup.PopupEntity(Loc.GetString("vg-centrifuge-pried"), ent, user);
            QueueDel(ent);
            return;
        }

        // vg13 is_open_container().
        if (Solution(args.Used) is not { } soln || _openable.IsClosed(args.Used, user))
            return;

        args.Handled = true;
        if (soln.Comp.Solution.Volume <= 0)
        {
            if (_container.Insert(args.Used, ent.Comp.Cans))
                _popup.PopupEntity(Loc.GetString("vg-centrifuge-added-passive", ("count", ent.Comp.Cans.ContainedEntities.Count)), ent, user);
            return;
        }

        if (ent.Comp.Active.ContainedEntity != null)
        {
            _popup.PopupEntity(Loc.GetString("vg-centrifuge-has-active"), ent, user);
            return;
        }

        if (_container.Insert(args.Used, ent.Comp.Active))
            _popup.PopupEntity(Loc.GetString("vg-centrifuge-added-active"), ent, user);
    }

    private void OnInteractHand(Entity<VgCentrifugeComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Cans.ContainedEntities.Count == 0 && ent.Comp.Active.ContainedEntity == null)
        {
            _popup.PopupEntity(Loc.GetString("vg-centrifuge-nothing"), ent, args.User);
            return;
        }

        Eject(ent);
        _popup.PopupEntity(Loc.GetString("vg-centrifuge-removed"), ent, args.User);
    }

    private void Eject(Entity<VgCentrifugeComponent> ent)
    {
        _container.EmptyContainer(ent.Comp.Cans);
        _container.EmptyContainer(ent.Comp.Active);
    }

    private void OnAltVerb(Entity<VgCentrifugeComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-centrifuge-flush-verb"),
            Act = () => Flush(ent, user),
        });
    }

    /// <summary>vg13 flush().</summary>
    public void Flush(Entity<VgCentrifugeComponent> ent, EntityUid? user)
    {
        if (ent.Comp.Active.ContainedEntity is not { } active || Solution(active) is not { } from)
        {
            Popup(ent, user, "vg-centrifuge-needs-containers");
            return;
        }

        Popup(ent, user, "vg-centrifuge-groans");
        var mix = from.Comp.Solution;
        foreach (var can in ent.Comp.Cans.ContainedEntities.ToList())
        {
            if (mix.Contents.Count == 0)
                break;

            var reagent = mix.Contents[0];
            if (Solution(can) is { } to)
            {
                var amount = FixedPoint2.Min(reagent.Quantity, to.Comp.Solution.AvailableVolume);
                var moved = _solutions.RemoveReagent(from, reagent.Reagent, amount);
                _solutions.TryAddReagent(to, new Content.Shared.Chemistry.Reagent.ReagentQuantity(reagent.Reagent, moved), out _);
            }

            _container.Remove(can, ent.Comp.Cans);
        }

        if (ent.Comp.Cans.ContainedEntities.Count == 0 && mix.Contents.Count > 0)
        {
            Popup(ent, user, "vg-centrifuge-drain");
            _solutions.RemoveAllSolution(from);
        }

        if (mix.Contents.Count == 0)
        {
            Popup(ent, user, "vg-centrifuge-plops");
            _container.Remove(active, ent.Comp.Active);
        }
    }

    private void Popup(EntityUid uid, EntityUid? user, string message)
    {
        if (user != null)
            _popup.PopupEntity(Loc.GetString(message, ("centrifuge", uid)), uid, user.Value);
    }
}
