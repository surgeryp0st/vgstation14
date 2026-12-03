using System.Linq;
using Content.Server.Popups;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Chemistry.Tools;

/// <summary>
///     vg13 electrolyzer.dm. Small glass containers and soda cans go in, at most two: one active (a single reagent) and
///     one empty. A power cell then finds the reaction whose result is that reagent, runs it backwards as many times as
///     the reagent and the cell's charge (30 a reaction) allow, and puts the first reactant back in the active container
///     and the others in the empty one. Catalysts aren't made. Used in hand, the containers come out.
/// </summary>
public sealed partial class VgElectrolyzerSystem : EntitySystem
{
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private VgGrinderSystem _grinder = default!;

    private static readonly ProtoId<TagPrototype> DrinkCan = "DrinkCan";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgElectrolyzerComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgElectrolyzerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgElectrolyzerComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgElectrolyzerComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInit(Entity<VgElectrolyzerComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Containers = _container.EnsureContainer<Container>(ent, VgElectrolyzerComponent.ContainerId);
    }

    private void OnExamined(Entity<VgElectrolyzerComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-electrolyzer-examine", ("count", ent.Comp.Containers.ContainedEntities.Count)));
    }

    private void OnUseInHand(Entity<VgElectrolyzerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        foreach (var held in ent.Comp.Containers.ContainedEntities.ToList())
        {
            _container.Remove(held, ent.Comp.Containers);
            _hands.PickupOrDrop(args.User, held);
        }

        _popup.PopupEntity(Loc.GetString("vg-electrolyzer-removed"), ent, args.User);
    }

    /// <summary>vg13 allowed_containers: glassware and soda cans.</summary>
    private bool Allowed(EntityUid item)
    {
        if (!_solutions.TryGetFitsInDispenser(item, out _, out _))
            return false;
        return _grinder.IsGlassware(item) || _tag.HasTag(item, DrinkCan);
    }

    /// <summary>The container's one solution: what a dispenser fills.</summary>
    private Entity<SolutionComponent>? Solution(EntityUid item)
    {
        return _solutions.TryGetFitsInDispenser(item, out var soln, out _) ? soln : null;
    }

    private void OnInteractUsing(Entity<VgElectrolyzerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        var used = args.Used;
        var held = ent.Comp.Containers.ContainedEntities;

        if (_tool.HasQuality(used, ent.Comp.CutQuality))
        {
            args.Handled = true;
            if (held.Count > 0)
            {
                _popup.PopupEntity(Loc.GetString("vg-electrolyzer-has-beakers"), ent, user);
                return;
            }

            _popup.PopupEntity(Loc.GetString("vg-electrolyzer-disassemble"), ent, user);
            var coords = Transform(ent).Coordinates;
            foreach (var part in ent.Comp.Parts)
            {
                Spawn(part, coords);
            }

            QueueDel(ent);
            return;
        }

        if (HasComp<BatteryComponent>(used))
        {
            args.Handled = true;
            Electrolyze(ent, used, user);
            return;
        }

        if (!Allowed(used) || Solution(used) is not { } soln)
            return;

        args.Handled = true;
        // vg13 refuses anything over w_class small; SS14's beakers are a size up from vg13's, so the limit is Normal.
        if (_grinder.WClass(used) > 3)
        {
            _popup.PopupEntity(Loc.GetString("vg-electrolyzer-too-big", ("item", used)), ent, user);
            return;
        }

        if (soln.Comp.Solution.Contents.Count > 1)
        {
            _popup.PopupEntity(Loc.GetString("vg-electrolyzer-too-complex"), ent, user);
            return;
        }

        var filled = soln.Comp.Solution.Volume > 0;
        if (held.Count >= ent.Comp.MaxContainers)
        {
            _popup.PopupEntity(Loc.GetString("vg-electrolyzer-full"), ent, user);
            return;
        }

        if (held.Count == 1)
        {
            var otherFilled = Solution(held[0]) is { } other && other.Comp.Solution.Volume > 0;
            if (otherFilled == filled)
            {
                _popup.PopupEntity(Loc.GetString("vg-electrolyzer-need-pair"), ent, user);
                return;
            }
        }

        if (!_container.Insert(used, ent.Comp.Containers))
            return;

        _popup.PopupEntity(Loc.GetString(filled ? "vg-electrolyzer-added-active" : "vg-electrolyzer-added-empty", ("item", used)), ent, user);
    }

    /// <summary>The reaction that makes this reagent: vg13 matches the reaction's id to the reagent's.</summary>
    public ReactionPrototype? Unreaction(string reagent)
    {
        if (_proto.TryIndex<ReactionPrototype>(reagent, out var byId) && byId.Products.ContainsKey(reagent))
            return byId;

        return _proto.EnumeratePrototypes<ReactionPrototype>()
            .Where(r => r.Products.Count == 1 && r.Products.ContainsKey(reagent) && r.Reactants.Count > 0)
            .OrderBy(r => r.ID)
            .FirstOrDefault();
    }

    /// <summary>vg13 attackby(cell).</summary>
    public bool Electrolyze(Entity<VgElectrolyzerComponent> ent, EntityUid cell, EntityUid? user)
    {
        var held = ent.Comp.Containers.ContainedEntities;
        if (held.Count < 2)
        {
            Popup(ent, user, "vg-electrolyzer-need-pair");
            return false;
        }

        Entity<SolutionComponent>? active = null;
        Entity<SolutionComponent>? empty = null;
        foreach (var item in held)
        {
            if (Solution(item) is not { } soln)
                continue;
            switch (soln.Comp.Solution.Contents.Count)
            {
                case > 1:
                    Popup(ent, user, "vg-electrolyzer-too-complex");
                    return false;
                case 1:
                    active = soln;
                    break;
                default:
                    empty = soln;
                    break;
            }
        }

        if (active is not { } from || empty is not { } to)
        {
            Popup(ent, user, "vg-electrolyzer-need-both");
            return false;
        }

        var target = from.Comp.Solution.Contents[0];
        if (Unreaction(target.Reagent.Prototype) is not { } reaction)
        {
            Popup(ent, user, "vg-electrolyzer-no-reaction");
            return false;
        }

        var resultAmount = reaction.Products[target.Reagent.Prototype];
        var total = (int) Math.Floor(from.Comp.Solution.Volume.Float() / resultAmount.Float());
        var charge = _battery.GetCharge((cell, null));
        if (charge < ent.Comp.ChargePerReaction * total)
            total = (int) Math.Floor(charge / ent.Comp.ChargePerReaction);
        _battery.UseCharge(cell, ent.Comp.ChargePerReaction * total);

        _solutions.RemoveReagent(from, target.Reagent.Prototype, resultAmount * total);
        var primary = true;
        foreach (var (reagent, info) in reaction.Reactants)
        {
            if (info.Catalyst)
                continue;
            _solutions.TryAddReagent(primary ? from : to, reagent, info.Amount * total, out _);
            primary = false;
        }

        Popup(ent, user, "vg-electrolyzer-electrolyzes");
        return true;
    }

    private void Popup(EntityUid uid, EntityUid? user, string message)
    {
        if (user != null)
            _popup.PopupEntity(Loc.GetString(message), uid, user.Value);
    }
}
